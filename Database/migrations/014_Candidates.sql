-- One candidate list for every portal: dbo.Candidates. Safe to run more
-- than once.
--
-- dbo.MarksCandidate (007) already held the candidates of the Exam Portal,
-- the marks objection app and the OMR result app; the answer key objection
-- portal (KPSCObjections) kept its own in dbo.Candidate. This script:
--
-- 1. Renames dbo.MarksCandidate to dbo.Candidates, with its primary key,
--    default and index.
-- 2. Copies candidates found only in dbo.Candidate into dbo.Candidates, so
--    no candidate, and no name or date of birth behind an objection, is
--    lost. A registration number in both lists keeps its dbo.Candidates row;
--    the ones whose examination, name, date of birth or version codes differ
--    are listed first, to check. Then drops dbo.Candidate, in the same
--    transaction as the copy.
-- 3. Re-creates dbo.PaymentCreate (answer key portal) and
--    dbo.ExamPortalPaymentCreate (Exam Portal) to check the objection window
--    through dbo.Candidates.
--
-- ORDER: run it while the portals are stopped, after the builds that use
-- dbo.Candidates are copied in and before they start. Builds from before
-- this change use dbo.MarksCandidate (and the answer key portal
-- dbo.Candidate), so they fail once it has run; the new builds fail until it
-- has run. Every portal running on this database needs the new build: the
-- Exam Portal, and KPSCObjections, KPSCMarksObjection or KPSCOmrResult if any
-- of them still runs.
--
-- Going back to an older build needs the database backup taken before this
-- script.
--
-- dbo.CandidateOTP and dbo.UpdateCandidateOTP (the old OTP login) are not
-- touched.

SET XACT_ABORT ON;
GO

-- 1. Rename.
-- Both present (an unexpected state): stop here, changing nothing.
IF OBJECT_ID('dbo.MarksCandidate', 'U') IS NOT NULL AND OBJECT_ID('dbo.Candidates', 'U') IS NOT NULL
BEGIN
    RAISERROR('Both dbo.MarksCandidate and dbo.Candidates exist. Nothing was changed: check which holds the candidates first.', 16, 1);
    SET NOEXEC ON;
END
ELSE IF OBJECT_ID('dbo.MarksCandidate', 'U') IS NOT NULL
BEGIN
    BEGIN TRAN;

    EXEC sp_rename 'dbo.MarksCandidate', 'Candidates';

    IF OBJECT_ID('dbo.PK_MarksCandidate', 'PK') IS NOT NULL
        EXEC sp_rename 'dbo.PK_MarksCandidate', 'PK_Candidates', 'OBJECT';

    IF OBJECT_ID('dbo.DF_MarksCandidate_FailedLogins', 'D') IS NOT NULL
        EXEC sp_rename 'dbo.DF_MarksCandidate_FailedLogins', 'DF_Candidates_FailedLogins', 'OBJECT';

    IF INDEXPROPERTY(OBJECT_ID('dbo.Candidates'), 'IX_MarksCandidate_Exam', 'IndexID') IS NOT NULL
        EXEC sp_rename 'dbo.Candidates.IX_MarksCandidate_Exam', 'IX_Candidates_Exam', 'INDEX';

    COMMIT;

    PRINT 'dbo.MarksCandidate renamed to dbo.Candidates.';
END
GO

-- 2. Copy the answer key portal's candidates in and drop dbo.Candidate.
IF OBJECT_ID('dbo.Candidate', 'U') IS NOT NULL
BEGIN
    BEGIN TRAN;

    -- In both lists with different details: the dbo.Candidates row is kept.
    SELECT c.RegNo,
           c.ExamCode      AS CandidateExam, n.ExamCode      AS CandidatesExam,
           c.Name          AS CandidateName, n.Name          AS CandidatesName,
           c.Dob           AS CandidateDob,  n.Dob           AS CandidatesDob,
           c.P1VersionCode AS CandidateP1,   n.P1VersionCode AS CandidatesP1,
           c.P2VersionCode AS CandidateP2,   n.P2VersionCode AS CandidatesP2
    FROM dbo.Candidate c
    INNER JOIN dbo.Candidates n ON n.RegNo = c.RegNo
    WHERE ISNULL(c.ExamCode, '')      <> ISNULL(n.ExamCode, '')
       OR ISNULL(c.Name, '')          <> ISNULL(n.Name, '')
       OR ISNULL(c.Dob, '')           <> ISNULL(n.Dob, '')
       OR ISNULL(c.P1VersionCode, '') <> ISNULL(n.P1VersionCode, '')
       OR ISNULL(c.P2VersionCode, '') <> ISNULL(n.P2VersionCode, '')
    ORDER BY c.RegNo;

    INSERT INTO dbo.Candidates (Applno, RegNo, Name, Dob, P1VersionCode, P2VersionCode, ExamCode)
    SELECT c.Applno, c.RegNo, c.Name, c.Dob, c.P1VersionCode, c.P2VersionCode, c.ExamCode
    FROM dbo.Candidate c
    WHERE NOT EXISTS (SELECT 1 FROM dbo.Candidates n WHERE n.RegNo = c.RegNo);

    PRINT CAST(@@ROWCOUNT AS varchar(10)) + ' candidate(s) copied from dbo.Candidate to dbo.Candidates.';

    DROP TABLE dbo.Candidate;

    COMMIT;

    PRINT 'dbo.Candidate dropped.';
END
GO

-- 3. The two payment procedures. They differ only in name: each portal
-- calls its own.
IF OBJECT_ID('dbo.PaymentCreate', 'P') IS NOT NULL DROP PROCEDURE dbo.PaymentCreate;
GO

CREATE PROCEDURE dbo.PaymentCreate
    @RegNo           varchar(10),
    @MerchantOrderNo varchar(50),
    @FeePerObjection decimal(10, 2)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @Resource nvarchar(255) = N'KPSC_PAY_' + @RegNo;
    DECLARE @Count int, @PaymentId bigint, @Amount decimal(10, 2);

    BEGIN TRAN;

    -- Payments of one candidate are created one at a time, so two clicks at
    -- the same moment cannot both take the same drafts. Earlier payments that
    -- are still being verified do not block a new one: they keep their own
    -- objections, and only the current drafts go into the new payment.
    EXEC sp_getapplock @Resource = @Resource, @LockMode = 'Exclusive',
                       @LockOwner = 'Transaction', @LockTimeout = 10000;

    IF NOT EXISTS (SELECT 1
                   FROM dbo.Candidates c
                   INNER JOIN dbo.Exam e ON e.ExamCode = LTRIM(RTRIM(c.ExamCode))
                   WHERE c.RegNo = @RegNo
                     AND (e.ObjectionStart IS NULL OR e.ObjectionStart <= GETDATE())
                     AND (e.ObjectionEnd   IS NULL OR e.ObjectionEnd   >= GETDATE()))
    BEGIN
        COMMIT;
        SELECT 'WINDOW_CLOSED' AS Result, CAST(NULL AS decimal(10, 2)) AS Amount;
        RETURN;
    END

    SELECT @Count = COUNT(*) FROM dbo.Objections WHERE Regno = @RegNo AND PaymentId IS NULL;

    IF @Count = 0
    BEGIN
        COMMIT;
        SELECT 'NO_DRAFTS' AS Result, CAST(NULL AS decimal(10, 2)) AS Amount;
        RETURN;
    END

    SET @Amount = @Count * @FeePerObjection;

    INSERT INTO dbo.PaymentTransactions (RegNo, MerchantOrderNo, Amount, PaymentStatus, PaymentInitiatedAt)
    VALUES (@RegNo, @MerchantOrderNo, @Amount, 'PENDING', GETDATE());

    SET @PaymentId = SCOPE_IDENTITY();

    UPDATE dbo.Objections SET PaymentId = @PaymentId WHERE Regno = @RegNo AND PaymentId IS NULL;

    COMMIT;

    SELECT 'OK' AS Result, @Amount AS Amount;
END
GO

IF OBJECT_ID('dbo.ExamPortalPaymentCreate', 'P') IS NOT NULL DROP PROCEDURE dbo.ExamPortalPaymentCreate;
GO

CREATE PROCEDURE dbo.ExamPortalPaymentCreate
    @RegNo           varchar(10),
    @MerchantOrderNo varchar(50),
    @FeePerObjection decimal(10, 2)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @Resource nvarchar(255) = N'KPSC_PAY_' + @RegNo;
    DECLARE @Count int, @PaymentId bigint, @Amount decimal(10, 2);

    BEGIN TRAN;

    -- Payments of one candidate are created one at a time, so two clicks at
    -- the same moment cannot both take the same drafts.
    EXEC sp_getapplock @Resource = @Resource, @LockMode = 'Exclusive',
                       @LockOwner = 'Transaction', @LockTimeout = 10000;

    IF NOT EXISTS (SELECT 1
                   FROM dbo.Candidates c
                   INNER JOIN dbo.Exam e ON e.ExamCode = LTRIM(RTRIM(c.ExamCode))
                   WHERE c.RegNo = @RegNo
                     AND (e.ObjectionStart IS NULL OR e.ObjectionStart <= GETDATE())
                     AND (e.ObjectionEnd   IS NULL OR e.ObjectionEnd   >= GETDATE()))
    BEGIN
        COMMIT;
        SELECT 'WINDOW_CLOSED' AS Result, CAST(NULL AS decimal(10, 2)) AS Amount;
        RETURN;
    END

    SELECT @Count = COUNT(*) FROM dbo.Objections WHERE Regno = @RegNo AND PaymentId IS NULL;

    IF @Count = 0
    BEGIN
        COMMIT;
        SELECT 'NO_DRAFTS' AS Result, CAST(NULL AS decimal(10, 2)) AS Amount;
        RETURN;
    END

    SET @Amount = @Count * @FeePerObjection;

    INSERT INTO dbo.PaymentTransactions (RegNo, MerchantOrderNo, Amount, PaymentStatus, PaymentInitiatedAt)
    VALUES (@RegNo, @MerchantOrderNo, @Amount, 'PENDING', GETDATE());

    SET @PaymentId = SCOPE_IDENTITY();

    UPDATE dbo.Objections SET PaymentId = @PaymentId WHERE Regno = @RegNo AND PaymentId IS NULL;

    COMMIT;

    SELECT 'OK' AS Result, @Amount AS Amount;
END
GO

-- Ends the stop of step 1, if any, for the rest of this session.
SET NOEXEC OFF;
GO

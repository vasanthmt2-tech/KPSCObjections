-- One candidate list: dbo.MarksCandidate. The Exam Portal, the marks
-- objection app and the OMR result app already use it; the answer key
-- objection portal (KPSCObjections) now does too, so dbo.Candidate goes.
-- Safe to run more than once.
--
-- 1. dbo.PaymentCreate (the answer key portal's payment) checks the
--    objection window through dbo.MarksCandidate, as
--    dbo.ExamPortalPaymentCreate (009) already does.
-- 2. Candidates only in dbo.Candidate are copied into dbo.MarksCandidate, so
--    no candidate, and no name or date of birth behind an objection, is lost.
--    A registration number in both lists keeps its dbo.MarksCandidate row;
--    the ones whose examination, name, date of birth or version codes
--    differ are listed first, to check.
-- 3. dbo.Candidate is dropped, in the same transaction as the copy.
--
-- ORDER: deploy the portal builds that no longer use dbo.Candidate FIRST,
-- then run this script. An older answer key portal build fails once the
-- table is gone. The table can be brought back only from a database backup
-- (its rows stay in dbo.MarksCandidate).
--
-- dbo.CandidateOTP and dbo.UpdateCandidateOTP (the old OTP login) are not
-- touched.

SET XACT_ABORT ON;
GO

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
                   FROM dbo.MarksCandidate c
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

IF OBJECT_ID('dbo.Candidate', 'U') IS NOT NULL
BEGIN
    BEGIN TRAN;

    -- In both lists with different details: the dbo.MarksCandidate row is kept.
    SELECT c.RegNo,
           c.ExamCode      AS CandidateExam, m.ExamCode      AS MarksCandidateExam,
           c.Name          AS CandidateName, m.Name          AS MarksCandidateName,
           c.Dob           AS CandidateDob,  m.Dob           AS MarksCandidateDob,
           c.P1VersionCode AS CandidateP1,   m.P1VersionCode AS MarksCandidateP1,
           c.P2VersionCode AS CandidateP2,   m.P2VersionCode AS MarksCandidateP2
    FROM dbo.Candidate c
    INNER JOIN dbo.MarksCandidate m ON m.RegNo = c.RegNo
    WHERE ISNULL(c.ExamCode, '')      <> ISNULL(m.ExamCode, '')
       OR ISNULL(c.Name, '')          <> ISNULL(m.Name, '')
       OR ISNULL(c.Dob, '')           <> ISNULL(m.Dob, '')
       OR ISNULL(c.P1VersionCode, '') <> ISNULL(m.P1VersionCode, '')
       OR ISNULL(c.P2VersionCode, '') <> ISNULL(m.P2VersionCode, '')
    ORDER BY c.RegNo;

    INSERT INTO dbo.MarksCandidate (Applno, RegNo, Name, Dob, P1VersionCode, P2VersionCode, ExamCode)
    SELECT c.Applno, c.RegNo, c.Name, c.Dob, c.P1VersionCode, c.P2VersionCode, c.ExamCode
    FROM dbo.Candidate c
    WHERE NOT EXISTS (SELECT 1 FROM dbo.MarksCandidate m WHERE m.RegNo = c.RegNo);

    PRINT CAST(@@ROWCOUNT AS varchar(10)) + ' candidate(s) copied from dbo.Candidate to dbo.MarksCandidate.';

    DROP TABLE dbo.Candidate;

    COMMIT;

    PRINT 'dbo.Candidate dropped.';
END
GO

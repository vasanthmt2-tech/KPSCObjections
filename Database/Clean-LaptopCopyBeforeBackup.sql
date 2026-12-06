-- Cleans the laptop's copy of KPSC_OBJECTIONS before it is backed up and
-- restored on the server. For the laptop only: it deletes every objection,
-- payment and marks objection, so it refuses to run on any other machine.
--
-- ORDER
--   1. Back up the database as it is, and keep that backup on the laptop:
--      it is the only way back.
--   2. Run this script.
--   3. Take the backup for the server.
--
-- REMOVES
--   - Import tables the portal never reads, holding full application records
--     (parents' names, addresses, caste, disability, criminal-case status,
--     driving licence numbers): dbo.Applicant and the two Excel sheets
--     dbo.['Rows 65536-131070$'] and dbo.['Rows 131071-147067$'].
--   - Leftover result imports: dbo.OmrResult1, dbo.P1Result, dbo.P2Result
--     (the portal reads dbo.OmrResult).
--   - Test activity: every key answer objection with its documents, every
--     payment, every marks objection with its document, the old OTP login's
--     codes, and candidates' wrong date-of-birth counts and locks.
--
-- KEEPS
--   Examinations and their windows, subjects, candidates, key answers, final
--   keys, OMR results, admin users and the admin audit trail (its trigger
--   refuses deletes, and it is not turned off).
--
-- All or nothing: an error undoes the whole script. Safe to run again.

USE KPSC_OBJECTIONS;
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF CONVERT(sysname, SERVERPROPERTY('MachineName')) <> N'LAPTOP-GMN21FCD'
BEGIN
    RAISERROR(N'This script cleans only the laptop copy (LAPTOP-GMN21FCD). Nothing was changed.', 16, 1);
    RETURN;
END

BEGIN TRANSACTION;

-- 1. Import tables with full application records
IF OBJECT_ID(N'dbo.Applicant', N'U') IS NOT NULL
    DROP TABLE dbo.Applicant;

IF OBJECT_ID(N'dbo.[''Rows 65536-131070$'']', N'U') IS NOT NULL
    DROP TABLE dbo.['Rows 65536-131070$'];

IF OBJECT_ID(N'dbo.[''Rows 131071-147067$'']', N'U') IS NOT NULL
    DROP TABLE dbo.['Rows 131071-147067$'];

-- 2. Leftover result imports
IF OBJECT_ID(N'dbo.OmrResult1', N'U') IS NOT NULL
    DROP TABLE dbo.OmrResult1;

IF OBJECT_ID(N'dbo.P1Result', N'U') IS NOT NULL
    DROP TABLE dbo.P1Result;

IF OBJECT_ID(N'dbo.P2Result', N'U') IS NOT NULL
    DROP TABLE dbo.P2Result;

-- 3. Test activity. Objections before payments: each objection points to its payment.
DELETE FROM dbo.Objections;
DELETE FROM dbo.ObjectionsDocument;
DELETE FROM dbo.PaymentTransactions;
DELETE FROM dbo.MarksObjection;
DELETE FROM dbo.CandidateOTP;

UPDATE dbo.Candidates
SET FailedLogins = 0, LockedUntil = NULL
WHERE FailedLogins <> 0 OR LockedUntil IS NOT NULL;

COMMIT TRANSACTION;

-- What is left: the first five should be 0, the rest are kept.
SELECT 'Objections' AS TableName, COUNT(*) AS Rows FROM dbo.Objections
UNION ALL SELECT 'ObjectionsDocument', COUNT(*) FROM dbo.ObjectionsDocument
UNION ALL SELECT 'PaymentTransactions', COUNT(*) FROM dbo.PaymentTransactions
UNION ALL SELECT 'MarksObjection', COUNT(*) FROM dbo.MarksObjection
UNION ALL SELECT 'Import tables left', COUNT(*) FROM sys.tables
          WHERE name IN (N'Applicant', N'''Rows 65536-131070$''', N'''Rows 131071-147067$''',
                         N'OmrResult1', N'P1Result', N'P2Result')
UNION ALL SELECT 'Candidates', COUNT(*) FROM dbo.Candidates
UNION ALL SELECT 'KeyAnswers', COUNT(*) FROM dbo.KeyAnswers
UNION ALL SELECT 'OmrKeyAnswers', COUNT(*) FROM dbo.OmrKeyAnswers
UNION ALL SELECT 'OmrResult', COUNT(*) FROM dbo.OmrResult;

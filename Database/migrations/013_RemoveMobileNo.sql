-- Candidates' mobile numbers are no longer kept: candidates log in with
-- registration number, examination and date of birth (012), and nothing
-- else used the number. Drops MobileNo, and the numbers in it, from
-- dbo.MarksCandidate (Exam Portal; dbo.Candidates once 014 has renamed it)
-- and dbo.Candidate (answer key objection portal). Safe to run more than
-- once, before or after 014.
--
-- ORDER: deploy the portal build that no longer reads or writes MobileNo
-- FIRST, then run this script. An older build's candidate upload and
-- candidate list fail once the column is gone.
--
-- The numbers cannot be recovered afterwards except from a database backup.

IF COL_LENGTH('dbo.MarksCandidate', 'MobileNo') IS NOT NULL
    ALTER TABLE dbo.MarksCandidate DROP COLUMN MobileNo;
GO

IF COL_LENGTH('dbo.Candidate', 'MobileNo') IS NOT NULL
    ALTER TABLE dbo.Candidate DROP COLUMN MobileNo;
GO

IF COL_LENGTH('dbo.Candidates', 'MobileNo') IS NOT NULL
    ALTER TABLE dbo.Candidates DROP COLUMN MobileNo;
GO

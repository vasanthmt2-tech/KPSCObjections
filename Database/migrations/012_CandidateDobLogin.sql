-- Answer key objection portal (KPSCObjections): candidates log in with
-- registration number, examination and date of birth instead of an OTP
-- (Login.aspx.cs). Safe to run more than once.
--
-- FailedLogins counts wrong dates of birth in a row; after
-- CandidateLoginMaxFailures (Web.config) the registration number is locked
-- until LockedUntil. The same columns dbo.MarksCandidate already has
-- (007_MarksCandidate.sql).
--
-- dbo.CandidateOTP and dbo.UpdateCandidateOTP are no longer used by the
-- portal. They are left in place; drop them once no older version of the
-- portal runs against this database.

IF COL_LENGTH('dbo.Candidate', 'FailedLogins') IS NULL
    ALTER TABLE dbo.Candidate
        ADD FailedLogins int NOT NULL CONSTRAINT DF_Candidate_FailedLogins DEFAULT (0);
GO

IF COL_LENGTH('dbo.Candidate', 'LockedUntil') IS NULL
    ALTER TABLE dbo.Candidate ADD LockedUntil datetime2(0) NULL;
GO

-- Candidates without a date of birth cannot log in any more: list them.
SELECT ExamCode, RegNo, Name
FROM dbo.Candidate
WHERE LTRIM(RTRIM(ISNULL(Dob, ''))) = ''
ORDER BY ExamCode, RegNo;
GO

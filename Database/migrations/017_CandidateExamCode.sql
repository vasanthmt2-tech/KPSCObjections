-- Candidates' examination code, the same as dbo.Exam's. dbo.Candidates.ExamCode
-- was char(1) and could be empty: an examination code longer than one
-- character could not be uploaded, and a candidate without a code could never
-- log in. It becomes varchar(5) NOT NULL, like dbo.Exam.ExamCode, and must name
-- an examination in dbo.Exam (FK_Candidates_Exam).
--
-- The candidate upload saves the selected examination's code with every
-- candidate, and the candidate login matches examination, registration number
-- and date of birth (after the captcha). A registration number still belongs
-- to one examination only.
--
-- ORDER: after 014 (which names the table dbo.Candidates). Safe while either
-- build runs, and safe to run more than once.
--
-- Stops, changing nothing, if any candidate has no examination code or one
-- that is not in dbo.Exam: its first result lists them. Set their ExamCode to
-- an examination in dbo.Exam, or delete those candidates, and run it again.

SET XACT_ABORT ON;
GO

-- 1. Candidates the change cannot keep: no examination, or an unknown one
IF EXISTS (SELECT 1 FROM dbo.Candidates c
           WHERE NOT EXISTS (SELECT 1 FROM dbo.Exam e WHERE e.ExamCode = LTRIM(RTRIM(c.ExamCode))))
BEGIN
    SELECT x.ExamCode, COUNT(*) AS Candidates, MIN(c.RegNo) AS FirstRegNo, MAX(c.RegNo) AS LastRegNo
    FROM dbo.Candidates c
    CROSS APPLY (SELECT CASE WHEN NULLIF(LTRIM(RTRIM(c.ExamCode)), '') IS NULL THEN '(none)'
                             ELSE CAST(LTRIM(RTRIM(c.ExamCode)) AS varchar(10)) END AS ExamCode) x
    WHERE NOT EXISTS (SELECT 1 FROM dbo.Exam e WHERE e.ExamCode = LTRIM(RTRIM(c.ExamCode)))
    GROUP BY x.ExamCode
    ORDER BY x.ExamCode;

    RAISERROR('Candidates without a known examination code (listed above): nothing was changed. Set their ExamCode to an examination in dbo.Exam, or delete them, and run this script again.', 16, 1);
    SET NOEXEC ON;
END
GO

-- 2. varchar(5) NOT NULL, like dbo.Exam.ExamCode (the index on it is rebuilt)
IF EXISTS (SELECT 1 FROM sys.columns
           WHERE object_id = OBJECT_ID('dbo.Candidates') AND name = 'ExamCode'
             AND (TYPE_NAME(user_type_id) <> 'varchar' OR max_length <> 5 OR is_nullable = 1))
BEGIN
    BEGIN TRANSACTION;

    IF INDEXPROPERTY(OBJECT_ID('dbo.Candidates'), 'IX_Candidates_Exam', 'IndexID') IS NOT NULL
        DROP INDEX IX_Candidates_Exam ON dbo.Candidates;

    ALTER TABLE dbo.Candidates ALTER COLUMN ExamCode varchar(5) NOT NULL;

    UPDATE dbo.Candidates SET ExamCode = LTRIM(RTRIM(ExamCode))
    WHERE ExamCode <> LTRIM(RTRIM(ExamCode));

    CREATE INDEX IX_Candidates_Exam ON dbo.Candidates (ExamCode);

    COMMIT;

    PRINT 'dbo.Candidates.ExamCode is now varchar(5) NOT NULL.';
END
GO

-- 3. Every candidate's examination must exist
IF OBJECT_ID('dbo.FK_Candidates_Exam', 'F') IS NULL
BEGIN
    ALTER TABLE dbo.Candidates WITH CHECK
        ADD CONSTRAINT FK_Candidates_Exam FOREIGN KEY (ExamCode) REFERENCES dbo.Exam (ExamCode);

    PRINT 'FK_Candidates_Exam added.';
END
GO

SET NOEXEC OFF;
GO

-- The provisional key for answer key objections (dbo.KeyAnswers.MasterAnswer)
-- becomes text, varchar(20) like the final key's dbo.OmrKeyAnswers.MasterAnswer,
-- so a key answer can be GRACE or several answers ("1/2") as well as one
-- option 1 to 4. Keys already uploaded keep their value ("2" stays "2").
--
-- Safe to run more than once, and at any time: builds that upload and read
-- one-option keys keep working after it. The upload of a key with GRACE or
-- several answers needs it.

SET XACT_ABORT ON;
GO

IF EXISTS (SELECT 1 FROM sys.columns
           WHERE object_id = OBJECT_ID('dbo.KeyAnswers') AND name = 'MasterAnswer'
             AND TYPE_NAME(system_type_id) = 'int')
BEGIN
    BEGIN TRAN;

    -- Statistics on the column (SQL Server makes some by itself) would block
    -- the change; they are made again when needed.
    DECLARE @dropStats nvarchar(max) = N'';

    SELECT @dropStats = @dropStats + N'DROP STATISTICS dbo.KeyAnswers.' + QUOTENAME(s.name) + N'; '
    FROM sys.stats s
    INNER JOIN sys.stats_columns sc ON sc.object_id = s.object_id AND sc.stats_id = s.stats_id
    WHERE s.object_id = OBJECT_ID('dbo.KeyAnswers')
      AND sc.column_id = COLUMNPROPERTY(OBJECT_ID('dbo.KeyAnswers'), 'MasterAnswer', 'ColumnId')
      AND (s.auto_created = 1 OR s.user_created = 1);

    EXEC (@dropStats);

    ALTER TABLE dbo.KeyAnswers ALTER COLUMN MasterAnswer varchar(20) NULL;

    COMMIT;

    PRINT 'dbo.KeyAnswers.MasterAnswer is now varchar(20).';
END
GO

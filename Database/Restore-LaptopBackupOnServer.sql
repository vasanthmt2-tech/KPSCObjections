/*
  Restores the laptop's KPSC_OBJECTIONS backup on the production SQL Server.

  Run it in SQL Server Management Studio on the server, connected as a
  sysadmin, with the Objections application pool STOPPED:
    1. Copy the .bak file to the server, to a folder the SQL Server service
       can read and write (for example the instance's Backup folder).
    2. Set the four values in the SETTINGS block below.
    3. Run the whole script (F5) and read the Messages tab.

  What it does
    - Checks first, and changes nothing if a check fails:
        * SQL Server is 2014 or newer (the laptop runs 2014);
        * the backup file can be read and is not damaged;
        * the application's login (the User ID in the server's
          connectionStrings.config) exists on this server;
        * if KPSC_OBJECTIONS already exists, it holds no objections,
          payments or marks objections: the laptop copy has none, so
          restoring would delete them. Set AllowReplaceWithData to 1 only
          if they are not needed.
    - If KPSC_OBJECTIONS already exists: backs it up next to the .bak file
      (KPSC_OBJECTIONS_before-restore_<date>.bak) and restores over it,
      keeping its file locations. Otherwise creates it in the server's
      default data and log folders.
    - Gives the application's login only the rights it needs (hosting
      guide 4.3): read, write, execute, and no changes to the audit trail.
    - Shows what the restored database holds.

  The backup already has migrations 001 to 018 (there is no 016). After the
  restore, run migrations/019_MarksObtDecimals.sql.

  Way back: restore the KPSC_OBJECTIONS_before-restore_<date>.bak this
  script made, the same way.
*/

USE master;
GO
SET NOCOUNT ON;
SET NOEXEC OFF;

IF OBJECT_ID(N'tempdb..#RestoreSettings') IS NOT NULL
    DROP TABLE #RestoreSettings;

CREATE TABLE #RestoreSettings
(
    BackupFile           nvarchar(400) NOT NULL,
    DatabaseName         sysname       NOT NULL,
    AppLogin             sysname       NOT NULL,
    AllowReplaceWithData bit           NOT NULL
);

-- ============================== SETTINGS ==============================
INSERT INTO #RestoreSettings (BackupFile, DatabaseName, AppLogin, AllowReplaceWithData)
VALUES
(
    N'D:\Backup\KPSC_OBJECTIONS_for-server_2026-12-06_2.bak', -- where you copied the backup
    N'KPSC_OBJECTIONS',                                     -- keep as it is
    N'kpsc_exam_app',                                       -- User ID in the server's connectionStrings.config
    0                                                       -- 1 only to replace objections and payments (see above)
);
-- ======================================================================
GO

-- 1. Checks: nothing is changed in this step.
SET NOCOUNT ON;

DECLARE @file nvarchar(400), @db sysname, @login sysname, @allow bit;
SELECT @file = BackupFile, @db = DatabaseName, @login = AppLogin, @allow = AllowReplaceWithData
FROM #RestoreSettings;

DECLARE @stop nvarchar(2000) = NULL;
DECLARE @sql nvarchar(max);

IF CAST(PARSENAME(CONVERT(varchar(32), SERVERPROPERTY('ProductVersion')), 4) AS int) < 12
    SET @stop = N'This SQL Server is older than SQL Server 2014, so the laptop backup cannot be restored on it.';

IF @stop IS NULL AND SUSER_ID(@login) IS NULL
    SET @stop = N'There is no login ' + QUOTENAME(@login) + N' on this server. Set AppLogin to the User ID in the '
              + N'server''s connectionStrings.config, or create the login first (hosting guide 4.3).';

IF @stop IS NULL
BEGIN
    BEGIN TRY
        SET @sql = N'RESTORE VERIFYONLY FROM DISK = N''' + REPLACE(@file, N'''', N'''''') + N''' WITH CHECKSUM;';
        EXEC (@sql);
    END TRY
    BEGIN CATCH
        SET @stop = N'The backup file could not be read (' + ERROR_MESSAGE() + N'). Check the path in BackupFile, '
                  + N'and that the SQL Server service account can read that folder.';
    END CATCH
END

IF @stop IS NULL AND DB_ID(@db) IS NOT NULL
BEGIN
    DECLARE @objections int = 0, @payments int = 0, @marks int = 0;

    IF OBJECT_ID(QUOTENAME(@db) + N'.dbo.Objections', N'U') IS NOT NULL
    BEGIN
        SET @sql = N'SELECT @n = COUNT(*) FROM ' + QUOTENAME(@db) + N'.dbo.Objections;';
        EXEC sp_executesql @sql, N'@n int OUTPUT', @n = @objections OUTPUT;
    END

    IF OBJECT_ID(QUOTENAME(@db) + N'.dbo.PaymentTransactions', N'U') IS NOT NULL
    BEGIN
        SET @sql = N'SELECT @n = COUNT(*) FROM ' + QUOTENAME(@db) + N'.dbo.PaymentTransactions;';
        EXEC sp_executesql @sql, N'@n int OUTPUT', @n = @payments OUTPUT;
    END

    IF OBJECT_ID(QUOTENAME(@db) + N'.dbo.MarksObjection', N'U') IS NOT NULL
    BEGIN
        SET @sql = N'SELECT @n = COUNT(*) FROM ' + QUOTENAME(@db) + N'.dbo.MarksObjection;';
        EXEC sp_executesql @sql, N'@n int OUTPUT', @n = @marks OUTPUT;
    END

    IF @objections + @payments + @marks > 0 AND @allow = 0
        SET @stop = N'The server''s ' + @db + N' holds ' + CONVERT(nvarchar(12), @objections) + N' objections, '
                  + CONVERT(nvarchar(12), @payments) + N' payments and ' + CONVERT(nvarchar(12), @marks)
                  + N' marks objections. The laptop copy has none, so restoring would delete them. '
                  + N'If they are not needed, set AllowReplaceWithData to 1 and run the script again.';

    IF @stop IS NULL
       AND ((SELECT COUNT(*) FROM sys.master_files WHERE database_id = DB_ID(@db) AND type = 0) <> 1
         OR (SELECT COUNT(*) FROM sys.master_files WHERE database_id = DB_ID(@db) AND type = 1) <> 1)
        SET @stop = N'The server''s ' + @db + N' has more than one data or log file; restore it by hand '
                  + N'(SSMS: Databases > Restore Database) instead of with this script.';

    IF @stop IS NULL
        PRINT N'Existing ' + @db + N': ' + CONVERT(nvarchar(12), @objections) + N' objections, '
            + CONVERT(nvarchar(12), @payments) + N' payments, ' + CONVERT(nvarchar(12), @marks)
            + N' marks objections. It will be backed up, then replaced.';
END

IF @stop IS NOT NULL
BEGIN
    RAISERROR(N'STOPPED, nothing was changed: %s', 16, 1, @stop);
    SET NOEXEC ON;  -- the rest of the script is skipped
END
ELSE
    PRINT N'Checks passed.';
GO

-- 2. Safety backup of the existing database, then the restore.
SET NOCOUNT ON;

DECLARE @file nvarchar(400), @db sysname;
SELECT @file = BackupFile, @db = DatabaseName FROM #RestoreSettings;

DECLARE @dataPath nvarchar(400), @logPath nvarchar(400), @sql nvarchar(max);
DECLARE @existed bit = CASE WHEN DB_ID(@db) IS NULL THEN 0 ELSE 1 END;
DECLARE @singleUser bit = 0;

BEGIN TRY
    IF @existed = 1
    BEGIN
        SELECT @dataPath = physical_name FROM sys.master_files WHERE database_id = DB_ID(@db) AND type = 0;
        SELECT @logPath  = physical_name FROM sys.master_files WHERE database_id = DB_ID(@db) AND type = 1;

        DECLARE @folder nvarchar(400) = LEFT(@file, LEN(@file) - CHARINDEX(N'\', REVERSE(@file)) + 1);
        DECLARE @safety nvarchar(400) = @folder + @db + N'_before-restore_'
                                      + FORMAT(SYSDATETIME(), N'yyyy-MM-dd_HHmm') + N'.bak';

        BACKUP DATABASE @db TO DISK = @safety WITH COPY_ONLY, FORMAT, INIT, CHECKSUM;
        PRINT N'Safety backup of the existing database: ' + @safety;

        SET @sql = N'ALTER DATABASE ' + QUOTENAME(@db) + N' SET SINGLE_USER WITH ROLLBACK IMMEDIATE;';
        EXEC (@sql);
        SET @singleUser = 1;
    END
    ELSE
    BEGIN
        DECLARE @masterFolder nvarchar(400) =
            (SELECT LEFT(physical_name, LEN(physical_name) - CHARINDEX(N'\', REVERSE(physical_name)) + 1)
             FROM sys.master_files WHERE database_id = 1 AND file_id = 1);

        SET @dataPath = COALESCE(CONVERT(nvarchar(400), SERVERPROPERTY('InstanceDefaultDataPath')), @masterFolder) + @db + N'.mdf';
        SET @logPath  = COALESCE(CONVERT(nvarchar(400), SERVERPROPERTY('InstanceDefaultLogPath')),  @masterFolder) + @db + N'_log.ldf';
    END

    SET @sql = N'RESTORE DATABASE ' + QUOTENAME(@db)
             + N' FROM DISK = N''' + REPLACE(@file, N'''', N'''''') + N''''
             + N' WITH REPLACE, RECOVERY, CHECKSUM, STATS = 25'
             + N', MOVE N''KPSC_OBJECTIONS'' TO N''' + REPLACE(@dataPath, N'''', N'''''') + N''''
             + N', MOVE N''KPSC_OBJECTIONS_log'' TO N''' + REPLACE(@logPath, N'''', N'''''') + N''';';
    EXEC (@sql);

    -- The laptop's Windows account owned it; give it to the server's sa.
    SET @sql = N'ALTER AUTHORIZATION ON DATABASE::' + QUOTENAME(@db) + N' TO ' + QUOTENAME(SUSER_SNAME(0x01)) + N';';
    EXEC (@sql);

    SET @sql = N'ALTER DATABASE ' + QUOTENAME(@db) + N' SET MULTI_USER;';
    EXEC (@sql);

    PRINT N'Restored ' + @db + N' from ' + @file + N' (data: ' + @dataPath + N', log: ' + @logPath + N').';
END TRY
BEGIN CATCH
    DECLARE @error nvarchar(2048) = ERROR_MESSAGE();

    IF @singleUser = 1 AND DATABASEPROPERTYEX(@db, 'Status') = 'ONLINE'
    BEGIN
        SET @sql = N'ALTER DATABASE ' + QUOTENAME(@db) + N' SET MULTI_USER;';
        EXEC (@sql);
    END

    RAISERROR(N'STOPPED: %s If the restore had started, restore the safety backup the same way.', 16, 1, @error);
    SET NOEXEC ON;
END CATCH
GO

-- 3. The application's login: only the rights it needs (hosting guide 4.3).
SET NOCOUNT ON;

DECLARE @db sysname, @login sysname;
SELECT @db = DatabaseName, @login = AppLogin FROM #RestoreSettings;

DECLARE @inDb nvarchar(300) = QUOTENAME(@db) + N'.sys.sp_executesql';
DECLARE @sid varbinary(85) = SUSER_SID(@login);
DECLARE @user sysname = NULL, @sameName sysname = NULL, @sql nvarchar(max);

IF IS_SRVROLEMEMBER(N'sysadmin', @login) = 1
    PRINT N'Login ' + QUOTENAME(@login) + N' is a sysadmin, so it needs no database user. '
        + N'The hosting guide (4.3) recommends a login with only the rights the portal needs.';
ELSE
BEGIN
    EXEC @inDb N'SELECT @u = name FROM sys.database_principals WHERE sid = @sid;',
               N'@sid varbinary(85), @u sysname OUTPUT', @sid = @sid, @u = @user OUTPUT;

    IF @user IS NULL
    BEGIN
        EXEC @inDb N'SELECT @u = name FROM sys.database_principals WHERE name = @n;',
                   N'@n sysname, @u sysname OUTPUT', @n = @login, @u = @sameName OUTPUT;

        SET @sql = CASE WHEN @sameName IS NULL
                        THEN N'CREATE USER ' + QUOTENAME(@login) + N' FOR LOGIN ' + QUOTENAME(@login) + N';'
                        ELSE N'ALTER USER ' + QUOTENAME(@login) + N' WITH LOGIN = ' + QUOTENAME(@login) + N';' END;
        EXEC @inDb @sql;
        SET @user = @login;
    END

    SET @sql = N'ALTER ROLE db_datareader ADD MEMBER ' + QUOTENAME(@user) + N'; '
             + N'ALTER ROLE db_datawriter ADD MEMBER ' + QUOTENAME(@user) + N'; '
             + N'GRANT EXECUTE TO ' + QUOTENAME(@user) + N'; '
             + N'DENY UPDATE, DELETE ON dbo.AdminAudit TO ' + QUOTENAME(@user) + N';';
    EXEC @inDb @sql;

    PRINT N'Login ' + QUOTENAME(@login) + N' is database user ' + QUOTENAME(@user)
        + N': read, write and execute; no updates or deletes on the audit trail.';
END
GO

-- 4. What the restored database holds.
SET NOCOUNT ON;

DECLARE @db sysname;
SELECT @db = DatabaseName FROM #RestoreSettings;

DECLARE @inDb nvarchar(300) = QUOTENAME(@db) + N'.sys.sp_executesql';

EXEC @inDb N'
SELECT (SELECT COUNT(*) FROM dbo.Exam)                AS Exams,
       (SELECT COUNT(*) FROM dbo.Subject)             AS Papers,
       (SELECT COUNT(*) FROM dbo.Candidates)          AS Candidates,
       (SELECT COUNT(*) FROM dbo.AdminUsers)          AS AdminUsers,
       (SELECT COUNT(*) FROM dbo.Objections)          AS Objections,
       (SELECT COUNT(*) FROM dbo.PaymentTransactions) AS Payments;

SELECT e.ExamCode, e.ExamDescription, e.IsActive,
       e.ObjectionStart, e.ObjectionEnd, e.MarksObjectionStart, e.MarksObjectionEnd,
       (SELECT COUNT(*) FROM dbo.Candidates c WHERE c.ExamCode = e.ExamCode) AS Candidates
FROM dbo.Exam e
ORDER BY e.ExamCode;';

PRINT N'Done. Start the application pool, then follow "Check after going live" in the deployment checklist.';
GO

SET NOEXEC OFF;
GO

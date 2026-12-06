-- Removes the result window: dbo.Exam.ResultStart / ResultEnd. They were added
-- by 016_ResultWindow.sql, which has been withdrawn (it is no longer in the
-- repository). Candidates see their result as soon as it is uploaded, and the
-- admin OBJECTION WINDOW page sets only the two objection windows.
--
-- Safe to run more than once, and on a database that never had the columns
-- (it then changes nothing). Run it while the application pool is stopped: a
-- build that still has the result window reads these columns.

IF COL_LENGTH('dbo.Exam', 'ResultEnd') IS NOT NULL
    ALTER TABLE dbo.Exam DROP COLUMN ResultEnd;
GO

IF COL_LENGTH('dbo.Exam', 'ResultStart') IS NOT NULL
    ALTER TABLE dbo.Exam DROP COLUMN ResultStart;
GO

PRINT 'dbo.Exam has no result window columns.';
GO

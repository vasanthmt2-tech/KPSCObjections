-- Keeps three decimals in the result marks: dbo.OmrResult.MarksObt becomes
-- decimal(8,3) (it was decimal(7,2) from 008_OmrResult.sql). A paper marked
-- 1.5 per correct answer and -0.375 per question left blank has totals such
-- as 38.625, which decimal(7,2) stored as 38.62.
--
-- Results uploaded before this script keep their 2-decimal marks: upload the
-- result files again after running it. Safe to run more than once, and while
-- the application runs (a short lock on dbo.OmrResult).

IF EXISTS (SELECT 1
           FROM sys.columns
           WHERE object_id = OBJECT_ID('dbo.OmrResult')
             AND name = 'MarksObt'
             AND (precision <> 8 OR scale <> 3))
    ALTER TABLE dbo.OmrResult ALTER COLUMN MarksObt decimal(8,3) NOT NULL;
GO

PRINT 'dbo.OmrResult.MarksObt keeps three decimals.';
GO

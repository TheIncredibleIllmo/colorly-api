-- Adds one Admin action and drops a few rows older than a year, so the table cleans itself without a scheduled job.
CREATE OR ALTER PROCEDURE [dbo].[sp_RecordAdminAction]
    @UserId NVARCHAR(450), @Action NVARCHAR(128), @Path NVARCHAR(256), @StatusCode SMALLINT
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO [dbo].[AdminAuditLog] ([UserId], [Action], [Path], [StatusCode])
    VALUES (@UserId, @Action, @Path, @StatusCode);

    DELETE TOP (100) FROM [dbo].[AdminAuditLog] WHERE [OccurredAt] < DATEADD(YEAR, -1, GETUTCDATE());
END

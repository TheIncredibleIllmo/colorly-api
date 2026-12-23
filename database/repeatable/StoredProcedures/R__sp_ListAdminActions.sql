-- The Admin audit log, newest first. First result: one page. Second result: how many rows there are.
-- Username is NULL when the account is no longer in the database.
CREATE OR ALTER PROCEDURE [dbo].[sp_ListAdminActions] @Skip INT = 0, @Take INT = 20
AS
BEGIN
    SET NOCOUNT ON;

    SELECT a.[Id], a.[OccurredAt], a.[UserId], u.[Username], a.[Action], a.[Path], a.[StatusCode]
    FROM [dbo].[AdminAuditLog] a
    LEFT JOIN [dbo].[Users] u ON u.[Id] = a.[UserId] -- the base table: a suspended Admin's name still shows
    ORDER BY a.[Id] DESC
    OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;

    SELECT COUNT(*) AS [Total] FROM [dbo].[AdminAuditLog];
END

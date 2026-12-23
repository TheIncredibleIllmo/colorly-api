-- How many users match the admin user search (same filter as sp_SearchUsers), so the list can show "Page 1 of N".
CREATE OR ALTER PROCEDURE [dbo].[sp_CountUsers]
    @Q NVARCHAR(100) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SELECT COUNT(*)
    FROM [dbo].[Users]
    WHERE NULLIF(LTRIM(RTRIM(@Q)), '') IS NULL
       OR CHARINDEX(LTRIM(RTRIM(@Q)), [Username]) > 0
       OR CHARINDEX(LTRIM(RTRIM(@Q)), [Email]) > 0;
END

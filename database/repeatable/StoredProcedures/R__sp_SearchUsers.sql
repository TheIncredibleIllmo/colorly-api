-- Admin user list. Reads Users, not vw_ActiveUsers, on purpose: an Admin must see suspended and erased accounts too.
CREATE OR ALTER PROCEDURE [dbo].[sp_SearchUsers]
    @Q NVARCHAR(100) = NULL,
    @Skip INT = 0,
    @Take INT = 20
AS
BEGIN
    SET NOCOUNT ON;
    SELECT [Id], [Username], [Email], [AvatarPath], [IsDeleted], [ErasedAt], [CreatedAt]
    FROM [dbo].[Users]
    WHERE NULLIF(LTRIM(RTRIM(@Q)), '') IS NULL
       OR CHARINDEX(LTRIM(RTRIM(@Q)), [Username]) > 0
       OR CHARINDEX(LTRIM(RTRIM(@Q)), [Email]) > 0
    ORDER BY [CreatedAt] DESC, [Id]
    OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;
END

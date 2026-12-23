-- First result: one page of the shopping list, by brand and code, the order of a shop's rack. Second result: how many lines.
CREATE OR ALTER PROCEDURE [dbo].[sp_ListShoppingList] @UserId NVARCHAR(450), @Skip INT = 0, @Take INT = 50
AS
BEGIN
    SET NOCOUNT ON;
    SELECT p.[Id] AS [PaintId], p.[Name], p.[NameEs], b.[Name] AS [Brand], p.[BrandCode], p.[Category], p.[Finish], p.[HexCode],
           p.[IsDiscontinued], s.[Quantity], s.[AddedAt], ISNULL(i.[Quantity], 0) AS [PotsOwned], ISNULL(i.[IsLow], 0) AS [IsLow]
    FROM [dbo].[ShoppingListItems] s
    JOIN [dbo].[vw_ActivePaints] p ON p.[Id] = s.[PaintId]
    JOIN [dbo].[Brands] b ON b.[Id] = p.[BrandId] -- the base table: a retired brand's paints stay listed
    LEFT JOIN [dbo].[UserPaintInventory] i ON i.[UserId] = s.[UserId] AND i.[PaintId] = s.[PaintId]
    WHERE s.[UserId] = @UserId
    ORDER BY b.[Name], p.[BrandCodeNormalized], p.[Name], p.[Id]
    OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;

    SELECT COUNT(*) AS [Total]
    FROM [dbo].[ShoppingListItems] s
    JOIN [dbo].[vw_ActivePaints] p ON p.[Id] = s.[PaintId]
    WHERE s.[UserId] = @UserId;
END

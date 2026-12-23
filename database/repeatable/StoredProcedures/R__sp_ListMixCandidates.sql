-- The user's own paints worth trying in a two-paint mix for a color: at most 100, so the pairs stay cheap to compute.
-- Only opaque paints. A wash, an ink, a metallic or a primer does not mix the way the formula assumes, so those ranges stay out.
-- With more than 100 paints: the 70 nearest to the color, then the strongest, lightest and darkest, which pull a mix the most.
CREATE OR ALTER PROCEDURE [dbo].[sp_ListMixCandidates] @UserId NVARCHAR(450), @RgbR INT, @RgbG INT, @RgbB INT
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @L FLOAT, @A FLOAT, @B FLOAT;
    SELECT @L = [L], @A = [A], @B = [B] FROM [dbo].[fn_RGBtoLAB](@RgbR, @RgbG, @RgbB);

    WITH owned AS (
        SELECT p.[Id], b.[Name] AS [Brand], p.[BrandCode], p.[Name], p.[NameEs], p.[HexCode], p.[RgbR], p.[RgbG], p.[RgbB],
               ROW_NUMBER() OVER (ORDER BY SQUARE(p.[LabL] - @L) + SQUARE(p.[LabA] - @A) + SQUARE(p.[LabB] - @B)) AS [Near],
               ROW_NUMBER() OVER (ORDER BY SQUARE(p.[LabA]) + SQUARE(p.[LabB]) DESC) AS [Strong],
               ROW_NUMBER() OVER (ORDER BY p.[LabL] DESC) AS [Light],
               ROW_NUMBER() OVER (ORDER BY p.[LabL]) AS [Dark]
        FROM [dbo].[UserPaintInventory] i
        JOIN [dbo].[vw_ActivePaints] p ON p.[Id] = i.[PaintId]
        JOIN [dbo].[Brands] b ON b.[Id] = p.[BrandId]
        WHERE i.[UserId] = @UserId AND p.[LabL] IS NOT NULL
          AND NOT EXISTS (SELECT 1 FROM (VALUES
                (N'%Auxiliary%'), (N'%Metal%'), (N'%Chrome%'), (N'%Colorshift%'), (N'%Fluo%'), (N'%Ink%'), (N'%Wash%'), (N'%Shade%'),
                (N'%Contrast%'), (N'%Xpress%'), (N'%1-Step%'), (N'%Glaze%'), (N'%Transparent%'), (N'%Filter%'), (N'%Primer%'),
                (N'%Spray%'), (N'%Texture%'), (N'%Pigment%'), (N'%Effect%'), (N'%Special FX%'), (N'%Technical%'), (N'%Resin%')
            ) skip ([Pattern]) WHERE p.[Category] LIKE skip.[Pattern])
    )
    SELECT TOP (100) [Id], [Brand], [BrandCode], [Name], [NameEs], [HexCode], [RgbR], [RgbG], [RgbB]
    FROM owned
    ORDER BY CASE WHEN [Near] <= 70 THEN 0 WHEN [Strong] <= 16 OR [Light] <= 7 OR [Dark] <= 7 THEN 1 ELSE 2 END, [Near];
END

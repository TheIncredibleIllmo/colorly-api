-- AMMO by Mig Jimenez, unless an Admin already added it by hand.
INSERT INTO [dbo].[Brands] ([Name], [Slug])
SELECT N'AMMO by Mig Jimenez', N'ammo-by-mig-jimenez'
WHERE NOT EXISTS (SELECT 1 FROM [dbo].[Brands] WHERE [Slug] = N'ammo-by-mig-jimenez' OR [Name] = N'AMMO by Mig Jimenez');

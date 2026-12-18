-- How many pots of a paint the user owns. Existing rows count as one pot.
ALTER TABLE [dbo].[UserPaintInventory] ADD [Quantity] INT NOT NULL CONSTRAINT [DF_Inventory_Quantity] DEFAULT 1;
GO
ALTER TABLE [dbo].[UserPaintInventory] ADD CONSTRAINT [CK_Inventory_Quantity] CHECK ([Quantity] BETWEEN 1 AND 999);

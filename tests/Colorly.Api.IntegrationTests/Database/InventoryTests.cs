using System.Data;

namespace Colorly.Api.IntegrationTests.Database;

public class InventoryTests(DatabaseFixture database) : DatabaseTest(database)
{
    private const string Me = "user-1";
    private int _paint, _other;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        AddUser(Me);
        _paint = UpsertPaint(BrandId("vallejo"), "Red", (200, 20, 20), "70.951", "0000000000017");
        _other = UpsertPaint(BrandId("citadel"), "Blue", (20, 30, 200), "FK-02");
    }

    private object Mine(int paintId) => new { UserId = Me, PaintId = paintId };

    [Fact]
    public void Adding_to_inventory_twice_keeps_one_row_and_ignores_unknown_paints()
    {
        Execute("sp_AddToInventory", Mine(_paint));
        Execute("sp_AddToInventory", Mine(_paint));
        Execute("sp_AddToInventory", Mine(int.MaxValue));
        Execute("sp_AddFavoritePaint", Mine(_paint));

        using var page = QueryMultiple("sp_ListInventory", new { UserId = Me });
        Assert.True((bool)page.Read().Single().IsFavorite);
        Assert.Equal(1, page.ReadSingle<int>());
    }

    [Fact]
    public void The_count_starts_at_one_is_set_by_a_quantity_and_survives_adding_again()
    {
        Execute("sp_AddToInventory", Mine(_paint));
        Assert.Equal(1, Count($"UserPaintInventory WHERE PaintId = {_paint} AND Quantity = 1"));

        Execute("sp_AddToInventory", new { UserId = Me, PaintId = _paint, Quantity = 4 });
        Execute("sp_AddToInventory", Mine(_paint));
        Assert.Equal(1, Count($"UserPaintInventory WHERE PaintId = {_paint} AND Quantity = 4"));

        Execute("sp_AddToInventory", new { UserId = Me, PaintId = _other, Quantity = 2 });
        using var page = QueryMultiple("sp_ListInventory", new { UserId = Me, Sort = 1 });
        Assert.Equal([2, 4], page.Read().Select(row => (int)row.Quantity)); // Blue, then Red
    }

    [Fact]
    public void Existences_and_favorites_sort_by_category()
    {
        var zeta = UpsertPaint(BrandId("vallejo"), "Zeta paint", (10, 20, 30), code: "90.001", category: "Zeta");
        var alpha = UpsertPaint(BrandId("vallejo"), "Alpha paint", (40, 50, 60), code: "90.002", category: "Alpha");
        foreach (var paint in new[] { zeta, alpha })
        {
            Execute("sp_AddToInventory", Mine(paint));
            Execute("sp_AddFavoritePaint", Mine(paint));
        }

        List<string> owned;
        using (var page = QueryMultiple("sp_ListInventory", new { UserId = Me, Sort = (byte)7 }))
            owned = page.Read().Select(row => (string)row.Name).ToList();
        List<string> saved;
        using (var page = QueryMultiple("sp_ListFavoritePaints", new { UserId = Me, Sort = (byte)7 }))
            saved = page.Read().Select(row => (string)row.Name).ToList();

        Assert.Equal(["Alpha paint", "Zeta paint"], owned);
        Assert.Equal(["Alpha paint", "Zeta paint"], saved);
    }

    [Fact]
    public void The_table_refuses_a_count_below_one()
    {
        Execute("sp_AddToInventory", Mine(_paint));
        Assert.Equal(547, SqlError(() => Admin.Execute($"UPDATE UserPaintInventory SET Quantity = 0 WHERE PaintId = {_paint}")));
    }

    [Fact]
    public void Adding_says_whether_the_paint_exists()
    {
        Assert.True(Query("sp_AddToInventory", Mine(_paint)).Single().PaintExists);
        Assert.True(Query("sp_AddFavoritePaint", Mine(_paint)).Single().PaintExists);
        Assert.False(Query("sp_AddToInventory", Mine(int.MaxValue)).Single().PaintExists);
        Assert.False(Query("sp_AddFavoritePaint", Mine(int.MaxValue)).Single().PaintExists);
    }

    [Fact]
    public void Lists_report_the_total_even_when_the_page_is_empty()
    {
        Execute("sp_AddToInventory", Mine(_paint));
        Execute("sp_AddFavoritePaint", Mine(_paint));
        Execute("sp_AddFavoritePaint", Mine(_other));

        using (var inventory = QueryMultiple("sp_ListInventory", new { UserId = Me, Skip = 5 }))
        {
            Assert.Empty(inventory.Read());
            Assert.Equal(1, inventory.ReadSingle<int>());
        }

        using var favorites = QueryMultiple("sp_ListFavoritePaints", new { UserId = Me, Skip = 1, Take = 1 });
        Assert.Single(favorites.Read());
        Assert.Equal(2, favorites.ReadSingle<int>());
    }

    [Fact]
    public void Removing_from_inventory_removes_the_row()
    {
        Execute("sp_AddToInventory", Mine(_paint));
        Execute("sp_RemoveFromInventory", Mine(_paint));

        Assert.Empty(Query("sp_ListInventory", new { UserId = Me }));
    }

    [Fact]
    public void Favorites_can_be_added_twice_listed_and_removed()
    {
        Execute("sp_AddFavoritePaint", Mine(_paint));
        Execute("sp_AddFavoritePaint", Mine(_paint));
        Execute("sp_AddFavoritePaint", Mine(_other));
        Assert.Equal(2, Query("sp_ListFavoritePaints", new { UserId = Me }).Count);

        Execute("sp_RemoveFavoritePaint", Mine(_other));
        Assert.Equal(_paint, (int)Query("sp_ListFavoritePaints", new { UserId = Me }).Single().Id);
    }

    [Fact]
    public void Barcode_lookup_says_whether_the_caller_owns_the_paint()
    {
        Execute("sp_AddToInventory", Mine(_paint));

        Assert.True((bool)Query("sp_FindPaintByBarcode", new { Barcode = "0000000000017", UserId = Me }).Single().IsInInventory);
        Assert.False((bool)Query("sp_FindPaintByBarcode", new { Barcode = "0000000000017" }).Single().IsInInventory);
    }

    [Fact]
    public void Brand_code_lookup_ignores_unknown_tokens_and_ranks_the_preferred_brand_first()
    {
        var codes = new DataTable();
        codes.Columns.Add("Code", typeof(string));
        foreach (var code in new[] { "70951", "FK02", "17ML" }) codes.Rows.Add(code);

        var found = Query("sp_FindPaintsByBrandCode", new
        {
            Codes = codes.AsTableValuedParameter("dbo.CodeListTableType"),
            PreferredBrandId = BrandId("vallejo")
        });

        Assert.Equal([_paint, _other], found.Select(p => (int)p.Id));
    }
}

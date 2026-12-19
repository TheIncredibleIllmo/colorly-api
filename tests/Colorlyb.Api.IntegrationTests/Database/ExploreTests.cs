namespace Colorlyb.Api.IntegrationTests.Database;

public class ExploreTests(DatabaseFixture database) : DatabaseTest(database)
{
    private const string Me = "user-1";
    private int _vallejo, _citadel;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        AddUser(Me);
        (_vallejo, _citadel) = (BrandId("vallejo"), BrandId("citadel"));
    }

    private IEnumerable<string> Names(string procedure, object args)
    {
        using var page = QueryMultiple(procedure, args);
        return page.Read().Select(row => (string)row.Name).ToList();
    }

    [Theory]
    [InlineData(255, 255, 255, "White")]
    [InlineData(240, 240, 235, "White")]
    [InlineData(128, 128, 128, "Grey")]
    [InlineData(10, 10, 10, "Black")]
    [InlineData(200, 0, 0, "Red")]
    [InlineData(139, 0, 0, "Red")]
    [InlineData(255, 150, 180, "Pink")]
    [InlineData(255, 140, 0, "Orange")]
    [InlineData(230, 180, 150, "Pink")] // flesh tones
    [InlineData(110, 70, 30, "Brown")]
    [InlineData(255, 230, 0, "Yellow")]
    [InlineData(0, 160, 0, "Green")]
    [InlineData(60, 80, 40, "Green")]
    [InlineData(0, 0, 200, "Blue")]
    [InlineData(0, 200, 220, "Blue")]
    [InlineData(130, 0, 160, "Purple")]
    public void A_paint_is_put_in_the_color_family_a_painter_would_name(int r, int g, int b, string family)
    {
        var id = UpsertPaint(_vallejo, "Colour", (r, g, b));

        Assert.Equal(family, Admin.ExecuteScalar<string>("SELECT ColorFamily FROM Paints WHERE Id = @id", new { id }));
    }

    [Fact]
    public void Explore_brands_count_active_paints_and_categories_and_list_brands_without_paints()
    {
        UpsertPaint(_vallejo, "White", (255, 255, 255), "70.951", category: "Model Color");
        UpsertPaint(_vallejo, "Black", (0, 0, 0), "70.950", category: "Model Color");
        UpsertPaint(_vallejo, "Clear", (250, 250, 250), "72.002", category: "Inks");
        UpsertPaint(_vallejo, "Plain", (1, 2, 3));
        var gone = UpsertPaint(_vallejo, "Old", (9, 9, 9), category: "Retired Range");
        Admin.Execute("UPDATE Paints SET IsDeleted = 1 WHERE Id = @gone", new { gone });
        UpsertPaint(_citadel, "Mephiston Red", (154, 17, 21), "21-03", category: "Base");

        var brands = Query("sp_ListExploreBrands").ToDictionary(brand => (string)brand.Name);

        Assert.Equal(5, brands.Count);
        Assert.Equal((4, 2), ((int)brands["Vallejo"].PaintCount, (int)brands["Vallejo"].CategoryCount));
        Assert.Equal((1, 1), ((int)brands["Citadel"].PaintCount, (int)brands["Citadel"].CategoryCount));
        Assert.Equal((0, 0), ((int)brands["AK"].PaintCount, (int)brands["AK"].CategoryCount));
        Assert.Equal(brands.Keys.Order(), brands.Keys);
    }

    [Fact]
    public void Explore_categories_have_a_count_and_up_to_five_preview_colors_in_the_brands_order()
    {
        foreach (var code in new[] { "70.955", "70.953", "70.951", "70.954", "70.952", "70.956", "70.950" })
            UpsertPaint(_vallejo, $"Paint {code}", (20 + code.Length, 30, 40), code, category: "Model Color");
        UpsertPaint(_vallejo, "Clear", (250, 250, 250), "72.002", category: "Inks");
        UpsertPaint(_vallejo, "Plain", (1, 2, 3));

        using var page = QueryMultiple("sp_ListExploreCategories", new { BrandId = _vallejo });
        var brand = page.Read().Single();
        var categories = page.Read().ToList();

        Assert.Equal(("Vallejo", 9, 2), ((string)brand.Name, (int)brand.PaintCount, (int)brand.CategoryCount));
        Assert.Equal(["Inks", "Model Color"], categories.Select(c => (string)c.Name));
        var model = categories.Single(c => (string)c.Name == "Model Color");
        Assert.Equal(7, (int)model.PaintCount);
        Assert.Equal(5, ((string)model.SampleHexCodes).Split(',').Length);

        using var unknown = QueryMultiple("sp_ListExploreCategories", new { BrandId = 999999 });
        Assert.Empty(unknown.Read());
        Assert.Empty(unknown.Read());
    }

    [Fact]
    public void Paints_are_filtered_by_text_in_the_name_or_the_code_however_the_code_is_typed()
    {
        var white = UpsertPaint(_vallejo, "Off White", (250, 250, 250), "70.951");
        UpsertPaint(_vallejo, "Black", (0, 0, 0), "70.950");
        UpsertPaint(_citadel, "Ceramite White", (240, 240, 240), "21-02");

        Assert.Equal(["Ceramite White", "Off White"], Names("sp_ListPaints", new { Q = "white", Sort = (byte)1 }));
        Assert.Equal(["Off White"], Names("sp_ListPaints", new { Q = "70.951" }));
        Assert.Equal(["Off White"], Names("sp_ListPaints", new { Q = "70951" }));
        Assert.Equal(["Off White"], Names("sp_ListPaints", new { Q = "70 951" }));
        Assert.Equal(["Ceramite White"], Names("sp_ListPaints", new { Q = "2102" }));
        Assert.Equal(["Off White"], Names("sp_ListPaints", new { Q = "Off", BrandId = _vallejo }));
        Assert.Empty(Names("sp_ListPaints", new { Q = "70.951", BrandId = _citadel }));
        Assert.NotEqual(0, white);
    }

    [Theory]
    [InlineData("%")]
    [InlineData("_")]
    [InlineData("\\")]
    [InlineData("[a-z]")]
    public void Wildcard_characters_in_the_text_are_taken_literally(string q)
    {
        UpsertPaint(_vallejo, "Plain", (250, 250, 250), "70.951");

        Assert.Empty(Names("sp_ListPaints", new { Q = q }));
    }

    [Fact]
    public void Paints_are_filtered_by_finish_family_and_whether_they_are_still_sold()
    {
        UpsertPaint(_vallejo, "Matt Red", (200, 0, 0), finish: "Matt");
        UpsertPaint(_vallejo, "Metal Red", (190, 10, 10), finish: "Metallic");
        UpsertPaint(_vallejo, "Matt Blue", (0, 0, 200), finish: "Matt");
        var old = UpsertPaint(_vallejo, "Old Blue", (0, 0, 190), finish: "Matt");
        Admin.Execute("UPDATE Paints SET IsDiscontinued = 1 WHERE Id = @old", new { old });

        Assert.Equal(["Matt Blue", "Matt Red", "Old Blue"], Names("sp_ListPaints", new { Finish = "matt", Sort = (byte)1 }));
        Assert.Equal(["Matt Red", "Metal Red"], Names("sp_ListPaints", new { ColorFamily = "Red", Sort = (byte)1 }));
        Assert.Equal(["Matt Blue", "Matt Red"], Names("sp_ListPaints", new { Finish = "Matt", Discontinued = false, Sort = (byte)1 }));
        Assert.Equal(["Old Blue"], Names("sp_ListPaints", new { Discontinued = true }));
    }

    [Fact]
    public void Paints_are_ordered_by_brand_code_by_name_or_by_color()
    {
        UpsertPaint(_vallejo, "Zinc", (0, 0, 200), "70.002");
        UpsertPaint(_vallejo, "Apple", (0, 160, 0), "70.003");
        UpsertPaint(_vallejo, "Lemon", (255, 230, 0), "70.001");
        UpsertPaint(_vallejo, "Cherry", (200, 0, 0), "70.004");
        UpsertPaint(_vallejo, "Snow", (255, 255, 255), "70.005");

        Assert.Equal(["Lemon", "Zinc", "Apple", "Cherry", "Snow"], Names("sp_ListPaints", new { BrandId = _vallejo }));
        Assert.Equal(["Lemon", "Zinc", "Apple", "Cherry", "Snow"], Names("sp_ListPaints", new { BrandId = _vallejo, Sort = (byte)2 }));
        Assert.Equal(["Apple", "Cherry", "Lemon", "Snow", "Zinc"], Names("sp_ListPaints", new { BrandId = _vallejo, Sort = (byte)1 }));
        // Rainbow order: red, yellow, green, blue, then white.
        Assert.Equal(["Cherry", "Lemon", "Apple", "Zinc", "Snow"], Names("sp_ListPaints", new { BrandId = _vallejo, Sort = (byte)3 }));
    }

    [Fact]
    public void The_brands_own_position_decides_the_default_order()
    {
        var late = UpsertPaint(_vallejo, "Alpha", (1, 2, 3), "70.001");
        var early = UpsertPaint(_vallejo, "Omega", (3, 2, 1), "70.002");
        Admin.Execute("UPDATE Paints SET Position = 2 WHERE Id = @late; UPDATE Paints SET Position = 1 WHERE Id = @early", new { late, early });

        Assert.Equal(["Omega", "Alpha"], Names("sp_ListPaints", new { BrandId = _vallejo }));
        Assert.Equal(["Alpha", "Omega"], Names("sp_ListPaints", new { BrandId = _vallejo, Sort = (byte)1 }));
    }

    [Fact]
    public void The_total_counts_every_paint_that_passes_the_filters_not_just_the_page()
    {
        foreach (var n in Enumerable.Range(1, 5))
            UpsertPaint(_vallejo, $"Red {n}", (200, 0, n), $"70.00{n}");
        UpsertPaint(_vallejo, "Blue", (0, 0, 200));

        using var page = QueryMultiple("sp_ListPaints", new { ColorFamily = "Red", Skip = 1, Take = 2 });

        Assert.Equal(2, page.Read().Count());
        Assert.Equal(5, page.ReadSingle<int>());
    }

    [Fact]
    public void Paints_say_what_the_user_favorited_and_owns_and_can_be_filtered_on_it()
    {
        var both = UpsertPaint(_vallejo, "Both", (200, 0, 0), "1");
        var favoriteOnly = UpsertPaint(_vallejo, "Favorite only", (190, 0, 0), "2");
        var ownedOnly = UpsertPaint(_vallejo, "Owned only", (180, 0, 0), "3");
        var neither = UpsertPaint(_vallejo, "Neither", (170, 0, 0), "4");
        foreach (var id in new[] { both, favoriteOnly }) Execute("sp_AddFavoritePaint", new { UserId = Me, PaintId = id });
        foreach (var id in new[] { both, ownedOnly }) Execute("sp_AddToInventory", new { UserId = Me, PaintId = id });

        using (var page = QueryMultiple("sp_ListPaints", new { UserId = Me, Sort = (byte)2 }))
        {
            var rows = page.Read().ToDictionary(row => (string)row.Name);
            Assert.Equal((true, true), ((bool)rows["Both"].IsFavorite, (bool)rows["Both"].InExistences));
            Assert.Equal((true, false), ((bool)rows["Favorite only"].IsFavorite, (bool)rows["Favorite only"].InExistences));
            Assert.Equal((false, true), ((bool)rows["Owned only"].IsFavorite, (bool)rows["Owned only"].InExistences));
            Assert.Equal((false, false), ((bool)rows["Neither"].IsFavorite, (bool)rows["Neither"].InExistences));
        }

        using (var anonymous = QueryMultiple("sp_ListPaints", new { Take = 1 }))
            Assert.Null(anonymous.Read().Single().IsFavorite);

        Assert.Equal(["Both", "Owned only"], Names("sp_ListPaints", new { UserId = Me, Owned = true, Sort = (byte)2 }));
        Assert.Equal(["Favorite only", "Neither"], Names("sp_ListPaints", new { UserId = Me, Owned = false, Sort = (byte)2 }));
        Assert.Equal(["Both", "Favorite only"], Names("sp_ListPaints", new { UserId = Me, Favorite = true, Sort = (byte)2 }));
        Assert.Equal(["Favorite only"], Names("sp_ListPaints", new { UserId = Me, Favorite = true, Owned = false }));
        Assert.NotEqual(0, neither);
    }

    [Fact]
    public void Flags_are_returned_only_for_paints_the_user_has_marked()
    {
        var both = UpsertPaint(_vallejo, "Both", (200, 0, 0), "1");
        var favoriteOnly = UpsertPaint(_vallejo, "Favorite only", (190, 0, 0), "2");
        var neither = UpsertPaint(_vallejo, "Neither", (170, 0, 0), "4");
        Execute("sp_AddFavoritePaint", new { UserId = Me, PaintId = both });
        Execute("sp_AddFavoritePaint", new { UserId = Me, PaintId = favoriteOnly });
        Execute("sp_AddToInventory", new { UserId = Me, PaintId = both });

        var flags = Query("sp_GetPaintFlags", new { UserId = Me, PaintIds = $"{both},{favoriteOnly},{neither},{both}," })
            .ToDictionary(flag => (int)flag.PaintId);

        Assert.Equal([both, favoriteOnly], flags.Keys.Order());
        Assert.Equal((true, true), ((bool)flags[both].IsFavorite, (bool)flags[both].InExistences));
        Assert.Equal((true, false), ((bool)flags[favoriteOnly].IsFavorite, (bool)flags[favoriteOnly].InExistences));
        Assert.Empty(Query("sp_GetPaintFlags", new { UserId = "someone-else", PaintIds = $"{both}" }));
    }

    [Fact]
    public void Existences_and_favorites_take_the_same_filters_and_sorts()
    {
        var red = UpsertPaint(_vallejo, "Red", (200, 0, 0), "70.001", finish: "Matt", category: "Model Color");
        var blue = UpsertPaint(_citadel, "Blue", (0, 0, 200), "21-01", finish: "Gloss", category: "Base");
        var green = UpsertPaint(_vallejo, "Green", (0, 160, 0), "70.003", finish: "Matt", category: "Game Color");
        foreach (var id in new[] { red, blue, green })
        {
            Execute("sp_AddToInventory", new { UserId = Me, PaintId = id });
            Execute("sp_AddFavoritePaint", new { UserId = Me, PaintId = id });
        }
        Execute("sp_RemoveFavoritePaint", new { UserId = Me, PaintId = blue });

        Assert.Equal(["Blue", "Green", "Red"], Names("sp_ListInventory", new { UserId = Me, Sort = (byte)1 }));
        Assert.Equal(["Green", "Red"], Names("sp_ListInventory", new { UserId = Me, BrandId = _vallejo, Sort = (byte)1 }));
        Assert.Equal(["Red"], Names("sp_ListInventory", new { UserId = Me, Category = "Model Color" }));
        Assert.Equal(["Green", "Red"], Names("sp_ListInventory", new { UserId = Me, Finish = "matt", Sort = (byte)1 }));
        Assert.Equal(["Red", "Green", "Blue"], Names("sp_ListInventory", new { UserId = Me, Sort = (byte)3 }));
        Assert.Equal(["Blue"], Names("sp_ListInventory", new { UserId = Me, Favorite = false }));
        Assert.Equal(["Red", "Green"], Names("sp_ListInventory", new { UserId = Me, Favorite = true, Sort = (byte)3 }));

        Assert.Equal(["Green", "Red"], Names("sp_ListFavoritePaints", new { UserId = Me, Sort = (byte)1 }));
        Assert.Equal(["Green"], Names("sp_ListFavoritePaints", new { UserId = Me, Q = "gre" }));
        Assert.Equal(["Green"], Names("sp_ListFavoritePaints", new { UserId = Me, ColorFamily = "Green" }));
        Assert.Empty(Names("sp_ListFavoritePaints", new { UserId = Me, Owned = false }));
        Assert.Equal(["Green", "Red"], Names("sp_ListFavoritePaints", new { UserId = Me, Owned = true, Sort = (byte)1 }));

        using var page = QueryMultiple("sp_ListInventory", new { UserId = Me, Finish = "Matt", Skip = 1, Take = 1, Sort = (byte)1 });
        Assert.Single(page.Read());
        Assert.Equal(2, page.ReadSingle<int>());
    }
}

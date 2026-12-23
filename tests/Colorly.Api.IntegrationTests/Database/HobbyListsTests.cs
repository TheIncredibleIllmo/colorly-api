using System.Data;

namespace Colorly.Api.IntegrationTests.Database;

/// <summary>What the procedures behind the shopping list, low stock, counting and projects do beyond the API tests: limits and edges.</summary>
public class HobbyListsTests(DatabaseFixture database) : DatabaseTest(database)
{
    private const string Me = "user-1";
    private int _red, _blue, _green;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        AddUser(Me);
        _red = UpsertPaint(BrandId("vallejo"), "Red", (200, 20, 20), "70.951");
        _blue = UpsertPaint(BrandId("citadel"), "Blue", (20, 30, 200));
        _green = UpsertPaint(BrandId("citadel"), "Green", (20, 200, 30));
    }

    private dynamic One(string procedure, object args) => Query(procedure, args).Single();

    [Fact]
    public void A_full_shopping_list_refuses_a_new_paint_but_still_changes_one_it_has()
    {
        Execute("sp_AddToShoppingList", new { UserId = Me, PaintId = _red, MaxRows = 1 });

        var refused = One("sp_AddToShoppingList", new { UserId = Me, PaintId = _blue, MaxRows = 1 });
        var changed = One("sp_AddToShoppingList", new { UserId = Me, PaintId = _red, Quantity = 3, MaxRows = 1 });

        Assert.True((bool)refused.LimitReached);
        Assert.False((bool)changed.LimitReached);
        Assert.Equal(1, Count("ShoppingListItems"));
        Assert.Equal(1, Count("ShoppingListItems WHERE Quantity = 3"));

        Execute("sp_RemoveFromShoppingList", new { UserId = Me, PaintId = _red });
        Assert.Equal(0, Count("ShoppingListItems"));
    }

    [Fact]
    public void Recipe_paints_fill_the_shopping_list_only_up_to_its_maximum()
    {
        Admin.Execute("""
            INSERT INTO PaintRecipes (UserId, Name) VALUES (@Me, 'Mix');
            INSERT INTO RecipeIngredients (RecipeId, PaintId, Ratio, [Order])
            SELECT SCOPE_IDENTITY(), Id, 0.33, Id FROM Paints;
            """, new { Me });

        var first = One("sp_AddRecipePaintsToShoppingList", new { UserId = Me, MaxRows = 2 });
        var second = One("sp_AddRecipePaintsToShoppingList", new { UserId = Me, MaxRows = 2 });
        var rest = One("sp_AddRecipePaintsToShoppingList", new { UserId = Me });

        Assert.Equal((2, true), ((int)first.Added, (bool)first.LimitReached));
        Assert.Equal((0, true), ((int)second.Added, (bool)second.LimitReached));
        Assert.Equal((1, false), ((int)rest.Added, (bool)rest.LimitReached));
    }

    [Fact]
    public void Buying_when_Existences_are_full_keeps_the_paint_on_the_list()
    {
        Execute("sp_AddToInventory", new { UserId = Me, PaintId = _red });
        Execute("sp_AddToShoppingList", new { UserId = Me, PaintId = _blue });

        var refused = One("sp_BuyShoppingListItem", new { UserId = Me, PaintId = _blue, MaxRows = 1 });

        Assert.True((bool)refused.LimitReached);
        Assert.Equal(1, Count("ShoppingListItems"));
        Assert.Equal(1, Count("UserPaintInventory"));

        using var list = QueryMultiple("sp_ListShoppingList", new { UserId = Me });
        Assert.Equal(_blue, (int)list.Read().Single().PaintId);
    }

    [Fact]
    public void A_count_stays_between_zero_and_999_and_respects_the_maximum()
    {
        Assert.Equal(0, (int)One("sp_AdjustInventory", new { UserId = Me, PaintId = _red, Delta = -5 }).Quantity);
        Execute("sp_AddToInventory", new { UserId = Me, PaintId = _red, Quantity = 990 });
        Assert.Equal(999, (int)One("sp_AdjustInventory", new { UserId = Me, PaintId = _red, Delta = 100 }).Quantity);

        var refused = One("sp_AdjustInventory", new { UserId = Me, PaintId = _blue, Delta = 1, MaxRows = 1 });
        Assert.Equal((true, 0), ((bool)refused.LimitReached, (int)refused.Quantity));
        Assert.Equal(1, Count("UserPaintInventory"));
    }

    [Fact]
    public void Marking_low_works_when_the_shopping_list_is_full()
    {
        Execute("sp_AddToInventory", new { UserId = Me, PaintId = _red });
        Execute("sp_AddToShoppingList", new { UserId = Me, PaintId = _blue });

        Assert.True((bool)One("sp_SetLowStock", new { UserId = Me, PaintId = _red, IsLow = true, MaxRows = 1 }).Owned);

        Assert.Equal(1, Count("UserPaintInventory WHERE IsLow = 1"));
        Assert.Equal(1, Count("ShoppingListItems"));
    }

    private (int Outcome, int? Id) SaveProject(int? id = null, int? maxRows = null, int? paintId = null)
    {
        var steps = new DataTable();
        foreach (var (name, type) in new[] { ("Order", typeof(short)), ("Stage", typeof(string)), ("PaintId", typeof(int)), ("RecipeId", typeof(int)), ("Note", typeof(string)), ("IsDone", typeof(bool)) })
            steps.Columns.Add(name, type);
        steps.Rows.Add((short)1, "Layer", paintId, null, null, false);

        var parameters = new DynamicParameters(new { UserId = Me, Name = "Army", Steps = steps.AsTableValuedParameter("dbo.ProjectStepTableType"), MaxRows = maxRows });
        parameters.Add("ProjectId", id, DbType.Int32, ParameterDirection.InputOutput);
        parameters.Add("Outcome", dbType: DbType.Int32, direction: ParameterDirection.Output);
        Execute("sp_SaveProject", parameters);
        return (parameters.Get<int>("Outcome"), parameters.Get<int?>("ProjectId"));
    }

    [Fact]
    public void Projects_have_a_maximum_that_deleting_frees_but_not_without_end()
    {
        for (var i = 0; i < 4; i++)
        {
            var (outcome, id) = SaveProject(maxRows: 1);
            Assert.Equal(0, outcome);
            Assert.Equal((2, null), SaveProject(maxRows: 1)); // full
            Assert.Equal(1, (int)One("sp_DeleteProject", new { ProjectId = id, UserId = Me }).AffectedRows);
        }

        Assert.Equal((2, null), SaveProject(maxRows: 1)); // four deleted ones are kept for each allowed one
        using var page = QueryMultiple("sp_ListProjects", new { UserId = Me });
        Assert.Empty(page.Read());
    }

    [Fact]
    public void A_refused_change_leaves_the_project_and_its_steps_as_they_were()
    {
        var (_, id) = SaveProject(paintId: _red);

        Assert.Equal(3, SaveProject(id, paintId: int.MaxValue).Outcome);

        using var project = QueryMultiple("sp_GetProject", new { ProjectId = id, UserId = Me });
        Assert.Equal("Army", (string)project.Read().Single().Name);
        Assert.Equal(_red, (int)project.Read().Single().PaintId);
    }

    [Fact]
    public void Mix_candidates_leave_out_ranges_that_do_not_mix_as_opaque_paint_and_stop_at_100()
    {
        var wash = UpsertPaint(BrandId("citadel"), "Nuln Oil", (20, 20, 20), category: "Shade");
        var metal = UpsertPaint(BrandId("vallejo"), "Silver", (180, 180, 180), category: "Metal Color");
        foreach (var paint in new[] { _red, wash, metal })
            Execute("sp_AddToInventory", new { UserId = Me, PaintId = paint });

        object target = new { UserId = Me, RgbR = 100, RgbG = 100, RgbB = 100 };
        Assert.Equal([_red], Query("sp_ListMixCandidates", target).Select(row => (int)row.Id));

        for (var i = 0; i < 120; i++)
            Execute("sp_AddToInventory", new { UserId = Me, PaintId = UpsertPaint(BrandId("vallejo"), $"Grey {i}", (60 + i, 60 + i, 60 + i), category: "Model Color") });
        var ids = Query("sp_ListMixCandidates", target).Select(row => (int)row.Id).ToList();
        Assert.Equal(100, ids.Count);
        Assert.Contains(_red, ids); // far from grey, but the strongest color there is
    }

    [Fact]
    public void Paints_near_a_lab_color_come_nearest_first_with_the_users_marks()
    {
        Execute("sp_AddToInventory", new { UserId = Me, PaintId = _green });
        var red = Admin.QuerySingle("SELECT * FROM dbo.fn_RGBtoLAB(200, 20, 20)");
        object Near(string? user, bool owned) => new { L = (double)red.L, A = (double)red.A, B = (double)red.B, UserId = user, OwnedOnly = owned };

        var anyone = Query("sp_FindPaintsNearLab", Near(null, false));
        Assert.Equal(_red, (int)anyone[0].PaintId);
        Assert.Null(anyone[0].InExistences);

        var mine = Query("sp_FindPaintsNearLab", Near(Me, true)).Single();
        Assert.Equal((_green, true, false), ((int)mine.PaintId, (bool)mine.InExistences, (bool)mine.IsFavorite));
    }
}

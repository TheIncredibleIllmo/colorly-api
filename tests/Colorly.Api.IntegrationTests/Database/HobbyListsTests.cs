using System.Data;

namespace Colorly.Api.IntegrationTests.Database;

/// <summary>What the procedures behind the shopping list, low stock, counting and projects do beyond the API tests: limits and edges.</summary>
public class HobbyListsTests(DatabaseFixture database) : DatabaseTest(database)
{
    private const string Me = "user-1";
    private int _red, _blue;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        AddUser(Me);
        _red = UpsertPaint(BrandId("vallejo"), "Red", (200, 20, 20), "70.951");
        _blue = UpsertPaint(BrandId("citadel"), "Blue", (20, 30, 200));
        UpsertPaint(BrandId("citadel"), "Green", (20, 200, 30));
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
            SELECT SCOPE_IDENTITY(), Id, 0.33, ROW_NUMBER() OVER (ORDER BY Id) FROM Paints;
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

    private (int Outcome, int? Id) SaveProject(int? id = null, int? maxRows = null, params int[] paintIds)
    {
        static DataTable Table(params (string Name, Type Type)[] columns)
        {
            var table = new DataTable();
            foreach (var (name, type) in columns)
                table.Columns.Add(name, type);
            return table;
        }

        var steps = Table(("Order", typeof(short)), ("Stage", typeof(string)), ("RecipeId", typeof(int)), ("Note", typeof(string)), ("IsDone", typeof(bool)));
        steps.Rows.Add((short)1, "Layer", null, null, false);
        var paints = Table(("StepOrder", typeof(short)), ("Order", typeof(byte)), ("PaintId", typeof(int)));
        foreach (var (index, paint) in paintIds.Index())
            paints.Rows.Add((short)1, (byte)(index + 1), paint);

        var parameters = new DynamicParameters(new
        {
            UserId = Me,
            Name = "Army",
            Steps = steps.AsTableValuedParameter("dbo.ProjectStepTableType"),
            StepPaints = paints.AsTableValuedParameter("dbo.ProjectStepPaintTableType"),
            MaxRows = maxRows
        });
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
        var (_, id) = SaveProject(paintIds: [_blue, _red]);

        Assert.Equal(3, SaveProject(id, paintIds: [_red, int.MaxValue]).Outcome);

        using var project = QueryMultiple("sp_GetProject", new { ProjectId = id, UserId = Me });
        Assert.Equal("Army", (string)project.Read().Single().Name);
        Assert.Single(project.Read());
        Assert.Equal([_blue, _red], project.Read().Select(paint => (int)paint.PaintId));
    }

    [Fact]
    public void A_step_holds_at_most_six_paints_and_none_twice()
    {
        var (_, id) = SaveProject(paintIds: [_red]);
        var step = Admin.ExecuteScalar<int>("SELECT Id FROM ProjectSteps WHERE ProjectId = @id", new { id });

        Assert.Equal(547, SqlError(() => Admin.Execute("INSERT INTO ProjectStepPaints VALUES (@step, 7, @_blue)", new { step, _blue })));
        Assert.Equal(2627, SqlError(() => Admin.Execute("INSERT INTO ProjectStepPaints VALUES (@step, 2, @_red)", new { step, _red })));
    }

    [Fact]
    public void A_project_photo_belongs_to_its_owner_up_to_the_maximum()
    {
        AddUser("someone-else");
        var (_, project) = SaveProject();

        (int Outcome, int? Id) Add(string user, int max)
        {
            var parameters = new DynamicParameters(new { ProjectId = project, UserId = user, BlobName = new string('a', 32), Width = 1600, Height = 800, MaxRows = max });
            parameters.Add("PhotoId", dbType: DbType.Int32, direction: ParameterDirection.Output);
            parameters.Add("Outcome", dbType: DbType.Int32, direction: ParameterDirection.Output);
            Execute("sp_AddProjectPhoto", parameters);
            return (parameters.Get<int>("Outcome"), parameters.Get<int?>("PhotoId"));
        }

        int SaveColors(string user, int photo, int? paint)
        {
            var colors = new DataTable { Columns = { { "Order", typeof(byte) }, { "X", typeof(decimal) }, { "Y", typeof(decimal) }, { "HexCode", typeof(string) }, { "PaintId", typeof(int) } } };
            colors.Rows.Add((byte)1, 0.5m, 0.5m, "#112233", paint);
            var parameters = new DynamicParameters(new { PhotoId = photo, ProjectId = project, UserId = user, Colors = colors.AsTableValuedParameter("dbo.ProjectPhotoColorTableType") });
            parameters.Add("Outcome", dbType: DbType.Int32, direction: ParameterDirection.Output);
            Execute("sp_SaveProjectPhotoColors", parameters);
            return parameters.Get<int>("Outcome");
        }

        var (added, id) = Add(Me, max: 1);
        Assert.Equal((0, 1, 2), (added, Add("someone-else", max: 1).Outcome, Add(Me, max: 1).Outcome));

        Assert.Equal((0, 1, 3), (SaveColors(Me, id!.Value, _red), SaveColors("someone-else", id.Value, _red), SaveColors(Me, id.Value, int.MaxValue)));
        Assert.Equal(1, Count("ProjectPhotoColors WHERE PaintId IS NOT NULL")); // the refused ones changed nothing

        foreach (var procedure in new[] { "sp_GetProjectPhoto", "sp_DeleteProjectPhoto" })
        {
            Assert.Empty(Query(procedure, new { PhotoId = id, ProjectId = project, UserId = "someone-else" }));
            Assert.Equal(new string('a', 32), (string)Query(procedure, new { PhotoId = id, ProjectId = project, UserId = Me }).Single().BlobName);
        }
        Assert.Equal(0, Count("ProjectPhotos") + Count("ProjectPhotoColors"));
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
}

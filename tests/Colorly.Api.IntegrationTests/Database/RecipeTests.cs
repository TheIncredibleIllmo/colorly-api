using System.Data;

namespace Colorly.Api.IntegrationTests.Database;

public class RecipeTests(DatabaseFixture database) : DatabaseTest(database)
{
    private const string Owner = "owner", Stranger = "stranger";
    private int _red, _blue;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        AddUser(Owner);
        AddUser(Stranger);
        _red = UpsertPaint(BrandId("vallejo"), "Red", (200, 20, 20));
        _blue = UpsertPaint(BrandId("vallejo"), "Blue", (20, 30, 200));
    }

    private static SqlMapper.ICustomQueryParameter Ingredients(params (int PaintId, decimal Ratio)[] rows)
    {
        var table = new DataTable();
        table.Columns.Add("PaintId", typeof(int));
        table.Columns.Add("Ratio", typeof(decimal));
        table.Columns.Add("Order", typeof(short));
        for (short i = 0; i < rows.Length; i++) table.Rows.Add(rows[i].PaintId, rows[i].Ratio, i + 1);
        return table.AsTableValuedParameter("dbo.RecipeIngredientTableType");
    }

    private int Create(params (int, decimal)[] rows)
    {
        var args = new DynamicParameters(new { UserId = Owner, Name = "Purple" });
        args.Add("Ingredients", Ingredients(rows));
        args.Add("RecipeId", dbType: DbType.Int32, direction: ParameterDirection.Output);
        Execute("sp_CreatePaintRecipe", args);
        return args.Get<int>("RecipeId");
    }

    private (List<dynamic> Recipe, List<dynamic> Ingredients) Get(int recipeId, string userId = Owner, bool isAdmin = false)
    {
        using var results = QueryMultiple("sp_GetRecipeById", new { RecipeId = recipeId, UserId = userId, IsAdmin = isAdmin });
        return (results.Read().ToList(), results.Read().ToList());
    }

    private int Update(int recipeId, string userId, string name, params (int, decimal)[] rows) =>
        (int)Query("sp_UpdateRecipe", new { RecipeId = recipeId, UserId = userId, Name = name, Ingredients = Ingredients(rows) })
            .Single().AffectedRows;

    private int Delete(int recipeId, string userId) =>
        (int)Query("sp_DeleteRecipe", new { RecipeId = recipeId, UserId = userId }).Single().AffectedRows;

    private (List<dynamic> Page, int Total) List(string userId)
    {
        using var results = QueryMultiple("sp_ListUserRecipes", new { UserId = userId });
        return (results.Read().ToList(), results.ReadSingle<int>());
    }

    [Fact]
    public void Create_saves_the_recipe_with_ordered_ingredients()
    {
        var recipe = Get(Create((_blue, 0.6m), (_red, 0.4m)));

        Assert.Equal("Purple", (string)recipe.Recipe.Single().Name);
        Assert.Equal([_blue, _red], recipe.Ingredients.Select(i => (int)i.PaintId));
        var list = List(Owner);
        Assert.Equal(1, list.Total);
        Assert.Equal((2, "#141EC8,#C81414"), ((int)list.Page.Single().IngredientCount, (string)list.Page.Single().HexCodes));
    }

    [Fact]
    public void Create_with_an_unknown_paint_saves_nothing()
    {
        Assert.Equal(547, SqlError(() => Create((_red, 0.5m), (int.MaxValue, 0.5m))));
        Assert.Equal(0, Count("PaintRecipes"));
    }

    [Fact]
    public void Recipes_are_private_except_to_admins()
    {
        var id = Create((_red, 1m));

        Assert.Empty(Get(id, Stranger).Recipe);
        Assert.Empty(Get(id, Stranger).Ingredients);
        Assert.Equal((0, 0), (List(Stranger).Page.Count, List(Stranger).Total));
        Assert.Single(Get(id, Stranger, isAdmin: true).Recipe);
    }

    [Fact]
    public void Only_the_owner_can_update()
    {
        var id = Create((_red, 1m));

        Assert.Equal(0, Update(id, Stranger, "Stolen", (_blue, 1m)));
        Assert.Equal(_red, (int)Get(id).Ingredients.Single().PaintId);
        Assert.Equal(1, Update(id, Owner, "Violet", (_blue, 1m)));
        Assert.Equal("Violet", (string)Get(id).Recipe.Single().Name);
        Assert.Equal(_blue, (int)Get(id).Ingredients.Single().PaintId);
    }

    [Fact]
    public void A_failed_update_leaves_the_recipe_unchanged()
    {
        var id = Create((_red, 1m));

        Assert.Equal(547, SqlError(() => Update(id, Owner, "Broken", (int.MaxValue, 1m))));
        Assert.Equal("Purple", (string)Get(id).Recipe.Single().Name);
        Assert.Equal(_red, (int)Get(id).Ingredients.Single().PaintId);
    }

    [Theory]
    [InlineData(128, 1024, true)]
    [InlineData(129, 1024, false)]
    [InlineData(128, 1025, false)]
    public void Names_and_descriptions_are_kept_whole_or_rejected(int nameLength, int descriptionLength, bool fits)
    {
        var id = Create((_red, 1m));
        var (name, description) = (new string('n', nameLength), new string('d', descriptionLength));
        void Save() => Query("sp_UpdateRecipe",
            new { RecipeId = id, UserId = Owner, Name = name, Description = description, Ingredients = Ingredients((_red, 1m)) });

        if (fits)
        {
            Save();
            var saved = Get(id).Recipe.Single();
            Assert.Equal(name, (string)saved.Name);
            Assert.Equal(description, (string)saved.Description);
        }
        else
        {
            Assert.Equal(2628, SqlError(Save)); // string would be truncated
            Assert.Equal("Purple", (string)Get(id).Recipe.Single().Name);
        }
    }

    [Theory]
    [InlineData(128, true)]
    [InlineData(129, false)]
    public void Create_applies_the_same_name_limit(int length, bool fits)
    {
        var args = new DynamicParameters(new { UserId = Owner, Name = new string('n', length) });
        args.Add("Ingredients", Ingredients((_red, 1m)));
        args.Add("RecipeId", dbType: DbType.Int32, direction: ParameterDirection.Output);

        if (fits)
            Execute("sp_CreatePaintRecipe", args);
        else
            Assert.Equal(2628, SqlError(() => Execute("sp_CreatePaintRecipe", args)));

        Assert.Equal(fits ? 1 : 0, Count("PaintRecipes"));
    }

    [Fact]
    public void A_deleted_paints_line_is_hidden_and_counted_as_missing()
    {
        var id = Create((_red, 0.5m), (_blue, 0.5m));
        Admin.Execute("UPDATE Paints SET IsDeleted = 1 WHERE Id = @_blue", new { _blue });

        var recipe = Get(id);
        var card = List(Owner).Page.Single();

        Assert.Equal([_red], recipe.Ingredients.Select(i => (int)i.PaintId));
        Assert.Equal(1, (int)recipe.Recipe.Single().MissingIngredients);
        Assert.Equal((1, 1, "#C81414"), ((int)card.IngredientCount, (int)card.MissingIngredients, (string)card.HexCodes));
        Assert.Equal(2, Count($"RecipeIngredients WHERE RecipeId = {id}")); // the line stays for the purge
    }

    [Fact]
    public void A_recipe_whose_paints_were_all_deleted_stays_with_no_ingredients()
    {
        var id = Create((_red, 0.5m), (_blue, 0.5m));
        Admin.Execute("UPDATE Paints SET IsDeleted = 1 WHERE Id IN (@_red, @_blue)", new { _red, _blue });

        var recipe = Get(id);
        var card = List(Owner).Page.Single();

        Assert.Single(recipe.Recipe);
        Assert.Empty(recipe.Ingredients);
        Assert.Equal(2, (int)recipe.Recipe.Single().MissingIngredients);
        Assert.Equal((0, 2), ((int)card.IngredientCount, (int)card.MissingIngredients));
        Assert.Null((string?)card.HexCodes);
    }

    [Fact]
    public void A_recipe_with_no_deleted_paints_has_nothing_missing()
    {
        var id = Create((_red, 0.5m), (_blue, 0.5m));

        Assert.Equal(0, (int)Get(id).Recipe.Single().MissingIngredients);
        Assert.Equal(0, (int)List(Owner).Page.Single().MissingIngredients);
    }

    [Fact]
    public void Saving_the_recipe_again_clears_the_missing_count()
    {
        var id = Create((_red, 0.5m), (_blue, 0.5m));
        Admin.Execute("UPDATE Paints SET IsDeleted = 1 WHERE Id = @_blue", new { _blue });

        Update(id, Owner, "Purple", (_red, 1m));

        Assert.Equal(0, (int)Get(id).Recipe.Single().MissingIngredients);
        Assert.Equal(1, Count($"RecipeIngredients WHERE RecipeId = {id}"));
    }

    [Fact]
    public void Only_the_owner_can_delete_and_delete_is_soft()
    {
        var id = Create((_red, 1m));

        Assert.Equal(0, Delete(id, Stranger));
        Assert.Equal(1, Delete(id, Owner));
        Assert.Equal(0, Delete(id, Owner));
        Assert.Equal((0, 0), (List(Owner).Page.Count, List(Owner).Total));
        Assert.Equal(1, Count("PaintRecipes WHERE IsDeleted = 1"));
    }
}

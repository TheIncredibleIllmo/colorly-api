using System.Net;
using System.Net.Http.Json;
using Colorly.Api.Common.Contracts;
using Colorly.Api.Features.Recipes;
using Colorly.Api.IntegrationTests.Database;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Colorly.Api.IntegrationTests.Api;

public sealed class ConvertRecipeTests(DatabaseFixture database) : DatabaseTest(database)
{
    private readonly DatabaseFixture _database = database;
    private WebApplicationFactory<Program> _api = null!;
    private HttpClient _alice = null!;
    private HttpClient _bob = null!;
    private HttpClient _admin = null!;
    private int _citadel, _vallejo, _ak;
    private int _red, _blue;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _api = ApiFactory.Create(_database.AppConnectionString, "Production");
        _alice = _api.CreateClient().SignInAs("alice");
        _bob = _api.CreateClient().SignInAs("bob");
        _admin = _api.CreateClient().SignInAsAdmin();
        (_citadel, _vallejo, _ak) = (BrandId("citadel"), BrandId("vallejo"), BrandId("ak"));
        _red = UpsertPaint(_citadel, "Mephiston Red", (154, 17, 21), "21-03", category: "Base");
        _blue = UpsertPaint(_citadel, "Macragge Blue", (20, 40, 160), "21-04", category: "Base");
    }

    private async Task<int> CreateRecipeAsync(HttpClient client, params (int PaintId, decimal Ratio)[] ingredients)
    {
        if (ingredients.Length == 0) ingredients = [(_red, 0.7m), (_blue, 0.3m)];
        using var response = await client.PostAsJsonAsync("/api/v1/recipes", new
        {
            name = "Purple",
            ingredients = ingredients.Select((i, index) => new { paintId = i.PaintId, ratio = i.Ratio, order = index + 1 })
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<RecipeDto>(Ct))!.Id;
    }

    private async Task<(HttpStatusCode Status, ConvertedRecipeDto? Recipe)> ConvertAsync(HttpClient client, int recipeId, int? brandId)
    {
        var query = brandId is null ? "" : $"?targetBrandId={brandId}";
        using var response = await client.GetAsync($"/api/v1/recipes/{recipeId}/convert{query}", Ct);
        return (response.StatusCode, response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<ConvertedRecipeDto>(Ct) : null);
    }

    [Fact]
    public async Task Each_ingredient_gets_the_closest_paint_of_the_target_brand_with_its_ratio_and_order()
    {
        var closeRed = UpsertPaint(_vallejo, "Close red", (150, 20, 25), "70.947", category: "Model Color");
        UpsertPaint(_vallejo, "Far orange", (230, 120, 20), "70.851");
        var closeBlue = UpsertPaint(_vallejo, "Close blue", (25, 45, 155), "70.962", category: "Game Color");
        var id = await CreateRecipeAsync(_alice);

        var (status, converted) = await ConvertAsync(_alice, id, _vallejo);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal((id, "Purple", _vallejo, "Vallejo", true), (converted!.RecipeId, converted.OriginalRecipeName, converted.TargetBrandId, converted.TargetBrand, converted.IsComplete));
        Assert.Equal([_red, _blue], converted.Ingredients.Select(i => i.OriginalPaint.Id));
        Assert.Equal([closeRed, closeBlue], converted.Ingredients.Select(i => i.EquivalentPaint!.PaintId));
        Assert.Equal([0.7m, 0.3m], converted.Ingredients.Select(i => i.Ratio));
        Assert.Equal([1, 2], converted.Ingredients.Select(i => i.Order));
        Assert.All(converted.Ingredients, i => Assert.Equal("Vallejo", i.EquivalentPaint!.Brand));
        Assert.Equal(["Model Color", "Game Color"], converted.Ingredients.Select(i => i.EquivalentPaint!.Category));
        Assert.Equal("Base", converted.Ingredients[0].OriginalPaint.Category);
        Assert.All(converted.Ingredients, i => Assert.Equal(i.EquivalentPaint!.Confidence, i.Confidence));
    }

    [Fact]
    public async Task An_exact_color_is_a_perfect_match_and_a_distant_one_is_flagged()
    {
        UpsertPaint(_vallejo, "Same red", (154, 17, 21), "70.1");
        UpsertPaint(_vallejo, "Yellow", (250, 230, 20), "70.2");
        var exact = await CreateRecipeAsync(_alice, (_red, 1m));
        var distant = await CreateRecipeAsync(_alice, (_blue, 0.5m), (_red, 0.5m));

        var (_, near) = await ConvertAsync(_alice, exact, _vallejo);
        var (_, far) = await ConvertAsync(_alice, distant, _vallejo);

        Assert.Equal(("Imperceptible", 100, false), (near!.Ingredients[0].EquivalentPaint!.MatchQuality, near.Ingredients[0].Confidence!.Value, near.HasPoorMatch));
        Assert.True(far!.HasPoorMatch); // the blue has no near paint, so its nearest is still returned, marked PoorMatch
        Assert.Equal("PoorMatch", far.Ingredients[0].EquivalentPaint!.MatchQuality);
        Assert.True(far.IsComplete);
    }

    [Fact]
    public async Task A_brand_with_no_paints_gives_no_equivalents_and_an_incomplete_conversion()
    {
        var id = await CreateRecipeAsync(_alice);

        var (status, converted) = await ConvertAsync(_alice, id, _ak);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.False(converted!.IsComplete);
        Assert.False(converted.HasPoorMatch);
        Assert.All(converted.Ingredients, i => Assert.Equal((null, null), (i.EquivalentPaint, i.Confidence)));
        Assert.Equal(2, converted.Ingredients.Count);
    }

    [Fact]
    public async Task Converting_to_the_recipes_own_brand_maps_each_paint_to_itself()
    {
        var id = await CreateRecipeAsync(_alice);

        var (_, converted) = await ConvertAsync(_alice, id, _citadel);

        Assert.Equal([_red, _blue], converted!.Ingredients.Select(i => i.EquivalentPaint!.PaintId));
        Assert.All(converted.Ingredients, i => Assert.InRange(i.EquivalentPaint!.DeltaE, 0d, 0.01)); // stored LAB is rounded to two decimals
    }

    [Fact]
    public async Task Converting_changes_nothing_stored()
    {
        UpsertPaint(_vallejo, "Close red", (150, 20, 25), "70.947");
        var id = await CreateRecipeAsync(_alice);

        await ConvertAsync(_alice, id, _vallejo);

        Assert.Equal(1, Count("PaintRecipes"));
        Assert.Equal(2, Count("RecipeIngredients"));
        Assert.Equal(2, Count($"RecipeIngredients WHERE PaintId IN ({_red}, {_blue})"));
    }

    [Fact]
    public async Task A_deleted_paints_line_is_left_out_and_a_deleted_paint_is_never_the_answer()
    {
        var closeRed = UpsertPaint(_vallejo, "Close red", (150, 20, 25), "70.947");
        var id = await CreateRecipeAsync(_alice, (_red, 0.5m), (_blue, 0.5m));
        Admin.Execute($"UPDATE Paints SET IsDeleted = 1 WHERE Id IN ({_red}, {closeRed})");
        var other = UpsertPaint(_vallejo, "Other blue", (20, 35, 190), "70.948");

        var (status, converted) = await ConvertAsync(_alice, id, _vallejo);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(_blue, Assert.Single(converted!.Ingredients).OriginalPaint.Id); // the deleted red is gone from the recipe
        Assert.NotEqual(closeRed, converted.Ingredients[0].EquivalentPaint?.PaintId); // and a deleted paint is not offered
        Assert.Equal(other, converted.Ingredients[0].EquivalentPaint!.PaintId);
    }

    [Fact]
    public async Task Someone_elses_recipe_is_not_found_even_for_an_admin()
    {
        var id = await CreateRecipeAsync(_alice);

        Assert.Equal(HttpStatusCode.NotFound, (await ConvertAsync(_bob, id, _vallejo)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await ConvertAsync(_admin, id, _vallejo)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await ConvertAsync(_alice, 999999, _vallejo)).Status);
    }

    [Fact]
    public async Task A_deleted_recipe_is_not_found()
    {
        var id = await CreateRecipeAsync(_alice);
        await _alice.DeleteAsync($"/api/v1/recipes/{id}", Ct);

        Assert.Equal(HttpStatusCode.NotFound, (await ConvertAsync(_alice, id, _vallejo)).Status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(999999)] // no such brand
    public async Task Rejects_a_missing_or_unknown_target_brand(int? brandId)
    {
        var id = await CreateRecipeAsync(_alice);

        Assert.Equal(HttpStatusCode.BadRequest, (await ConvertAsync(_alice, id, brandId)).Status);
    }

    [Fact]
    public async Task A_retired_brand_is_not_a_target()
    {
        var id = await CreateRecipeAsync(_alice);
        Admin.Execute($"UPDATE Brands SET IsActive = 0 WHERE Id = {_vallejo}");

        Assert.Equal(HttpStatusCode.BadRequest, (await ConvertAsync(_alice, id, _vallejo)).Status);
    }

    [Fact]
    public async Task Is_off_when_the_flag_is_off()
    {
        await using var off = ApiFactory.Create(_database.AppConnectionString, "Production",
            settings: new Dictionary<string, string> { ["FeatureManagement:RecipeConversion.Enabled"] = "false" });
        var id = await CreateRecipeAsync(_alice);
        using var client = off.CreateClient().SignInAs("alice");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await ConvertAsync(client, id, _vallejo)).Status);
    }

    [Fact]
    public async Task Needs_sign_in()
    {
        using var anonymous = _api.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await ConvertAsync(anonymous, 1, _vallejo)).Status);
    }
}

using System.Net;
using System.Net.Http.Json;
using Colorly.Api.Common.Contracts;
using Colorly.Api.Features.Recipes;
using Colorly.Api.IntegrationTests.Database;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Colorly.Api.IntegrationTests.Api;

public sealed class RecipesTests(DatabaseFixture database) : DatabaseTest(database)
{
    private const string Route = "/api/v1/recipes";

    private readonly DatabaseFixture _database = database;
    private WebApplicationFactory<Program> _api = null!;
    private HttpClient _alice = null!;
    private HttpClient _bob = null!;
    private HttpClient _admin = null!;
    private int _red, _blue;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _api = ApiFactory.Create(_database.AppConnectionString, "Production");
        _alice = _api.CreateClient().SignInAs("alice");
        _bob = _api.CreateClient().SignInAs("bob");
        _admin = _api.CreateClient().SignInAsAdmin();
        _red = UpsertPaint(BrandId("citadel"), "Red", (200, 20, 20));
        _blue = UpsertPaint(BrandId("vallejo"), "Blue", (20, 30, 200));
    }

    private object Body(string name = "Purple", string? description = null, params (int PaintId, decimal Ratio)[] ingredients) => new
    {
        name,
        description,
        ingredients = (ingredients.Length == 0 ? [(_red, 0.7m), (_blue, 0.3m)] : ingredients)
            .Select((i, index) => new { paintId = i.PaintId, ratio = i.Ratio, order = index + 1 })
    };

    private async Task<RecipeDto> CreateAsync(HttpClient client, object? body = null)
    {
        using var response = await client.PostAsJsonAsync(Route, body ?? Body(), Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<RecipeDto>(Ct))!;
    }

    private async Task<HttpStatusCode> SendAsync(HttpClient client, HttpMethod method, string path, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await client.SendAsync(request, Ct);
        return response.StatusCode;
    }

    [Fact]
    public async Task A_recipe_is_created_and_read_back_with_its_paints_in_order()
    {
        var created = await CreateAsync(_alice, Body("  Purple  ", "  Two coats  "));

        Assert.Equal(("Purple", "Two coats"), (created.Name, created.Description));
        Assert.Equal(DateTimeKind.Utc, created.CreatedAt.Kind);
        Assert.Equal([_red, _blue], created.Ingredients.Select(i => i.PaintId));
        Assert.Equal([0.7m, 0.3m], created.Ingredients.Select(i => i.Ratio));
        Assert.Equal(("Red", "Citadel"), (created.Ingredients[0].Paint.Name, created.Ingredients[0].Paint.Brand));

        var read = await _alice.GetFromJsonAsync<RecipeDto>($"{Route}/{created.Id}", Ct);
        Assert.Equal(created.Id, read!.Id);
        Assert.Equal(2, read.Ingredients.Count);
    }

    [Fact]
    public async Task The_owner_is_the_token_not_the_request()
    {
        await _alice.PostAsJsonAsync(Route, new { name = "Mine", userId = "bob", ingredients = new[] { new { paintId = _red, ratio = 1m, order = 1 } } }, Ct);

        Assert.Equal(1, Count("PaintRecipes WHERE UserId = 'alice'"));
        Assert.Equal(0, Count("PaintRecipes WHERE UserId = 'bob'"));
    }

    [Fact]
    public async Task Someone_elses_recipe_is_not_found_to_read_change_or_delete()
    {
        var recipe = await CreateAsync(_alice);
        var path = $"{Route}/{recipe.Id}";

        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(_bob, HttpMethod.Get, path));
        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(_bob, HttpMethod.Put, path, Body("Stolen")));
        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(_bob, HttpMethod.Delete, path));

        var intact = await _alice.GetFromJsonAsync<RecipeDto>(path, Ct);
        Assert.Equal("Purple", intact!.Name);
    }

    [Fact]
    public async Task An_admin_can_read_any_recipe_but_not_change_it()
    {
        var recipe = await CreateAsync(_alice);
        var path = $"{Route}/{recipe.Id}";

        Assert.Equal(HttpStatusCode.OK, await SendAsync(_admin, HttpMethod.Get, path));
        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(_admin, HttpMethod.Put, path, Body("Edited")));
        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(_admin, HttpMethod.Delete, path));
        Assert.Equal("Purple", (await _alice.GetFromJsonAsync<RecipeDto>(path, Ct))!.Name);
    }

    [Fact]
    public async Task Updating_replaces_name_description_and_ingredients()
    {
        var recipe = await CreateAsync(_alice);

        using var response = await _alice.PutAsJsonAsync($"{Route}/{recipe.Id}", Body("Violet", "Thin", (_blue, 1m)), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = (await response.Content.ReadFromJsonAsync<RecipeDto>(Ct))!;
        Assert.Equal(("Violet", "Thin"), (updated.Name, updated.Description));
        Assert.Equal([_blue], updated.Ingredients.Select(i => i.PaintId));
        Assert.NotNull(updated.UpdatedAt);
    }

    [Fact]
    public async Task A_deleted_recipe_is_gone_and_stays_in_the_table()
    {
        var recipe = await CreateAsync(_alice);

        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(_alice, HttpMethod.Delete, $"{Route}/{recipe.Id}"));
        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(_alice, HttpMethod.Get, $"{Route}/{recipe.Id}"));
        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(_alice, HttpMethod.Delete, $"{Route}/{recipe.Id}"));
        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(_alice, HttpMethod.Put, $"{Route}/{recipe.Id}", Body()));
        Assert.Equal(1, Count("PaintRecipes WHERE IsDeleted = 1"));
    }

    [Fact]
    public async Task A_deleted_paints_line_is_hidden_and_the_recipe_says_how_many_are_missing()
    {
        var recipe = await CreateAsync(_alice);
        Assert.Equal(0, recipe.MissingIngredients);
        Admin.Execute($"UPDATE Paints SET IsDeleted = 1 WHERE Id = {_blue}");

        var read = await _alice.GetFromJsonAsync<RecipeDto>($"{Route}/{recipe.Id}", Ct);
        var list = await _alice.GetFromJsonAsync<PaginatedRecipes>(Route, Ct);

        Assert.Equal([_red], read!.Ingredients.Select(i => i.PaintId));
        Assert.Equal(1, read.MissingIngredients);
        Assert.Equal((1, 1), (list!.Items.Single().IngredientCount, list.Items.Single().MissingIngredients));
    }

    [Fact]
    public async Task A_recipe_whose_paints_were_all_deleted_is_still_there_with_no_ingredients()
    {
        var recipe = await CreateAsync(_alice);
        Admin.Execute($"UPDATE Paints SET IsDeleted = 1 WHERE Id IN ({_red}, {_blue})");

        var read = await _alice.GetFromJsonAsync<RecipeDto>($"{Route}/{recipe.Id}", Ct);

        Assert.Empty(read!.Ingredients);
        Assert.Equal(2, read.MissingIngredients);
    }

    [Fact]
    public async Task The_list_holds_only_your_recipes_newest_first_with_swatches_and_a_total()
    {
        var first = await CreateAsync(_alice, Body("First"));
        var second = await CreateAsync(_alice, Body("Second", null, (_blue, 1m)));
        await CreateAsync(_bob, Body("Bob's"));

        var list = await _alice.GetFromJsonAsync<PaginatedRecipes>(Route, Ct);

        Assert.Equal(2, list!.Total);
        Assert.Equal([second.Id, first.Id], list.Items.Select(r => r.Id));
        Assert.Equal(1, list.Items[0].IngredientCount);
        Assert.Equal(["#141EC8"], list.Items[0].Swatches);
        Assert.Equal(2, list.Items[1].IngredientCount);
        Assert.Equal(["#C81414", "#141EC8"], list.Items[1].Swatches);
    }

    [Fact]
    public async Task The_list_pages_and_does_not_show_deleted_recipes()
    {
        var first = await CreateAsync(_alice, Body("First"));
        await CreateAsync(_alice, Body("Second"));
        await CreateAsync(_alice, Body("Third"));
        await SendAsync(_alice, HttpMethod.Delete, $"{Route}/{first.Id}");

        var page = await _alice.GetFromJsonAsync<PaginatedRecipes>($"{Route}?skip=1&take=5", Ct);

        Assert.Equal(2, page!.Total);
        Assert.Equal(["Second"], page.Items.Select(r => r.Name));
    }

    [Theory]
    [InlineData("take=0")]
    [InlineData("take=101")]
    [InlineData("skip=-1")]
    public async Task Rejects_a_page_out_of_range(string query) =>
        Assert.Equal(HttpStatusCode.BadRequest, await SendAsync(_alice, HttpMethod.Get, $"{Route}?{query}"));

    [Fact]
    public async Task Rejects_ratios_that_do_not_add_up_to_one()
    {
        Assert.Equal(HttpStatusCode.BadRequest, await SendAsync(_alice, HttpMethod.Post, Route, Body("Off", null, (_red, 0.5m), (_blue, 0.4m))));
        Assert.Equal(HttpStatusCode.BadRequest, await SendAsync(_alice, HttpMethod.Post, Route, Body("Over", null, (_red, 0.7m), (_blue, 0.7m))));
        Assert.Equal(0, Count("PaintRecipes"));
    }

    [Fact]
    public async Task Ratios_that_sum_to_less_than_one_are_rejected_and_a_clean_split_is_saved()
    {
        Assert.Equal(HttpStatusCode.BadRequest,
            await SendAsync(_alice, HttpMethod.Post, Route, Body("Thirds", null, (_red, 0.33m), (_blue, 0.33m), (_red, 0.33m))));
        Assert.Equal(HttpStatusCode.Created,
            await SendAsync(_alice, HttpMethod.Post, Route, Body("Quarters", null, (_red, 0.25m), (_blue, 0.75m))));
    }

    [Fact]
    public async Task Rejects_a_ratio_with_more_than_two_decimals_or_out_of_range()
    {
        Assert.Equal(HttpStatusCode.BadRequest, await SendAsync(_alice, HttpMethod.Post, Route, Body("Fine", null, (_red, 0.501m), (_blue, 0.499m))));
        Assert.Equal(HttpStatusCode.BadRequest, await SendAsync(_alice, HttpMethod.Post, Route, Body("Zero", null, (_red, 0m), (_blue, 1m))));
    }

    [Fact]
    public async Task Rejects_missing_too_many_or_unordered_ingredients()
    {
        Assert.Equal(HttpStatusCode.BadRequest, await SendAsync(_alice, HttpMethod.Post, Route, new { name = "None", ingredients = Array.Empty<object>() }));

        var tooMany = Enumerable.Range(0, RecipeFields.MaxIngredients + 1).Select(i => new { paintId = _red, ratio = 0.01m, order = i });
        Assert.Equal(HttpStatusCode.BadRequest, await SendAsync(_alice, HttpMethod.Post, Route, new { name = "Many", ingredients = tooMany }));

        var sameSpot = new[] { new { paintId = _red, ratio = 0.5m, order = 1 }, new { paintId = _blue, ratio = 0.5m, order = 1 } };
        Assert.Equal(HttpStatusCode.BadRequest, await SendAsync(_alice, HttpMethod.Post, Route, new { name = "Tie", ingredients = sameSpot }));
    }

    [Theory]
    [InlineData(128, 1024, HttpStatusCode.Created)]
    [InlineData(129, 1024, HttpStatusCode.BadRequest)]
    [InlineData(128, 1025, HttpStatusCode.BadRequest)]
    public async Task Names_and_descriptions_are_kept_whole_or_rejected(int nameLength, int descriptionLength, HttpStatusCode expected) =>
        Assert.Equal(expected, await SendAsync(_alice, HttpMethod.Post, Route, Body(new string('n', nameLength), new string('d', descriptionLength))));

    [Fact]
    public async Task Rejects_a_blank_name()
    {
        Assert.Equal(HttpStatusCode.BadRequest, await SendAsync(_alice, HttpMethod.Post, Route, Body("   ")));
        Assert.Equal(HttpStatusCode.BadRequest, await SendAsync(_alice, HttpMethod.Put, $"{Route}/1", Body("")));
    }

    [Fact]
    public async Task A_paint_that_does_not_exist_is_a_validation_error_and_saves_nothing()
    {
        Assert.Equal(HttpStatusCode.BadRequest,
            await SendAsync(_alice, HttpMethod.Post, Route, Body("Ghost", null, (_red, 0.5m), (999999, 0.5m))));
        Assert.Equal(0, Count("PaintRecipes"));

        var recipe = await CreateAsync(_alice);
        Assert.Equal(HttpStatusCode.BadRequest,
            await SendAsync(_alice, HttpMethod.Put, $"{Route}/{recipe.Id}", Body("Ghost", null, (999999, 1m))));
        Assert.Equal("Purple", (await _alice.GetFromJsonAsync<RecipeDto>($"{Route}/{recipe.Id}", Ct))!.Name);
    }

    [Theory]
    [InlineData("GET", "")]
    [InlineData("POST", "")]
    [InlineData("GET", "/1")]
    [InlineData("PUT", "/1")]
    [InlineData("DELETE", "/1")]
    public async Task Needs_sign_in(string method, string path)
    {
        using var anonymous = _api.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync(anonymous, new HttpMethod(method), Route + path));
    }
}

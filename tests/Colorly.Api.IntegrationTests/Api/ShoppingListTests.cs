using System.Net;
using System.Net.Http.Json;
using Colorly.Api.Features.Inventory;
using Colorly.Api.Features.ShoppingList;
using Colorly.Api.IntegrationTests.Database;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Colorly.Api.IntegrationTests.Api;

/// <summary>The shopping list, "running low" and counting pots, which work on each other.</summary>
public sealed class ShoppingListTests(DatabaseFixture database) : DatabaseTest(database)
{
    private const string Route = "/api/v1/users/me/shopping-list";
    private const string Existences = "/api/v1/users/me/inventory";

    private readonly DatabaseFixture _database = database;
    private WebApplicationFactory<Program> _api = null!;
    private HttpClient _alice = null!;
    private HttpClient _bob = null!;
    private int _red, _blue;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _api = ApiFactory.Create(_database.AppConnectionString, "Production");
        _alice = _api.CreateClient().SignInAs("alice");
        _bob = _api.CreateClient().SignInAs("bob");
        _red = UpsertPaint(BrandId("citadel"), "Red", (154, 17, 21), "21-03");
        _blue = UpsertPaint(BrandId("vallejo"), "Blue", (20, 30, 200), "70.925");
    }

    public override async ValueTask DisposeAsync()
    {
        _alice.Dispose();
        _bob.Dispose();
        await _api.DisposeAsync();
        await base.DisposeAsync();
    }

    private async Task<HttpStatusCode> SendAsync(HttpClient client, HttpMethod method, string path)
    {
        using var response = await client.SendAsync(new HttpRequestMessage(method, path), Ct);
        return response.StatusCode;
    }

    private async Task<T> PostAsync<T>(HttpClient client, string path)
    {
        using var response = await client.PostAsync(path, null, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private async Task<PaginatedShoppingList> ListAsync(HttpClient client) => (await client.GetFromJsonAsync<PaginatedShoppingList>(Route, Ct))!;

    private async Task<PaginatedInventory> OwnedAsync(HttpClient client) => (await client.GetFromJsonAsync<PaginatedInventory>(Existences, Ct))!;

    [Fact]
    public async Task A_paint_is_added_counted_listed_by_brand_and_removed()
    {
        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(_alice, HttpMethod.Put, $"{Route}/{_blue}"));
        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(_alice, HttpMethod.Put, $"{Route}/{_red}?quantity=3"));
        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(_alice, HttpMethod.Put, $"{Route}/{_red}")); // adding again keeps the count

        var list = await ListAsync(_alice);
        Assert.Equal(2, list.Total);
        Assert.Equal([("Citadel", "Red", 3), ("Vallejo", "Blue", 1)], list.Items.Select(item => (item.Brand, item.Name, item.Quantity)));
        Assert.Equal(DateTimeKind.Utc, list.Items[0].AddedAt.Kind);
        Assert.Equal((0, false), (list.Items[0].PotsOwned, list.Items[0].IsLow));
        Assert.Equal(0, (await ListAsync(_bob)).Total);

        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(_alice, HttpMethod.Delete, $"{Route}/{_red}"));
        Assert.Equal(1, (await ListAsync(_alice)).Total);
    }

    [Fact]
    public async Task An_unknown_paint_is_404_and_a_signed_out_visitor_401()
    {
        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(_alice, HttpMethod.Put, $"{Route}/999999"));
        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(_alice, HttpMethod.Post, $"{Route}/{_red}/bought"));
        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(_alice, HttpMethod.Post, $"{Existences}/999999/adjust?delta=1"));
        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(_alice, HttpMethod.Put, $"{Existences}/{_red}/low?isLow=true"));

        using var visitor = _api.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync(visitor, HttpMethod.Get, Route));
        Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync(visitor, HttpMethod.Post, $"{Route}/from-recipes"));
    }

    [Fact]
    public async Task Bought_moves_the_pots_to_Existences_and_the_paint_is_no_longer_low()
    {
        await SendAsync(_alice, HttpMethod.Put, $"{Existences}/{_red}?quantity=2");
        await SendAsync(_alice, HttpMethod.Put, $"{Existences}/{_red}/low?isLow=true");
        await SendAsync(_alice, HttpMethod.Put, $"{Route}/{_red}?quantity=3");
        var item = Assert.Single((await ListAsync(_alice)).Items);
        Assert.Equal((2, true), (item.PotsOwned, item.IsLow));

        var bought = await PostAsync<BoughtDto>(_alice, $"{Route}/{_red}/bought");

        Assert.Equal(5, bought.PotsOwned);
        Assert.Equal(0, (await ListAsync(_alice)).Total);
        var owned = Assert.Single((await OwnedAsync(_alice)).Items);
        Assert.Equal((5, false), (owned.Quantity, owned.IsLow));
    }

    [Fact]
    public async Task Marking_a_paint_low_puts_it_on_the_list_and_unmarking_leaves_the_list_alone()
    {
        await SendAsync(_alice, HttpMethod.Put, $"{Existences}/{_red}");

        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(_alice, HttpMethod.Put, $"{Existences}/{_red}/low?isLow=true"));
        Assert.True(Assert.Single((await OwnedAsync(_alice)).Items).IsLow);
        Assert.Equal(1, (await ListAsync(_alice)).Total);

        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(_alice, HttpMethod.Put, $"{Existences}/{_red}/low?isLow=false"));
        Assert.False(Assert.Single((await OwnedAsync(_alice)).Items).IsLow);
        Assert.Equal(1, (await ListAsync(_alice)).Total);
    }

    [Fact]
    public async Task Scanning_adds_a_pot_each_time_and_undo_takes_it_back()
    {
        Assert.Equal(1, (await PostAsync<PotsOwnedDto>(_alice, $"{Existences}/{_red}/adjust?delta=1")).Quantity);
        Assert.Equal(2, (await PostAsync<PotsOwnedDto>(_alice, $"{Existences}/{_red}/adjust?delta=1")).Quantity);
        Assert.Equal(1, (await PostAsync<PotsOwnedDto>(_alice, $"{Existences}/{_red}/adjust?delta=-1")).Quantity);
        Assert.Equal(0, (await PostAsync<PotsOwnedDto>(_alice, $"{Existences}/{_red}/adjust?delta=-1")).Quantity);
        Assert.Equal(0, (await OwnedAsync(_alice)).Total);
        Assert.Equal(HttpStatusCode.BadRequest, await SendAsync(_alice, HttpMethod.Post, $"{Existences}/{_red}/adjust?delta=0"));
    }

    [Fact]
    public async Task Ten_scans_at_the_same_moment_are_all_counted()
    {
        await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => PostAsync<PotsOwnedDto>(_alice, $"{Existences}/{_red}/adjust?delta=1")));

        Assert.Equal(10, Assert.Single((await OwnedAsync(_alice)).Items).Quantity);
    }

    [Fact]
    public async Task Recipe_paints_you_do_not_own_go_on_the_list_once()
    {
        var body = new { name = "Purple", ingredients = new[] { new { paintId = _red, ratio = 0.5m, order = 1 }, new { paintId = _blue, ratio = 0.5m, order = 2 } } };
        using var created = await _alice.PostAsJsonAsync("/api/v1/recipes", body, Ct);
        var recipeId = (await created.Content.ReadFromJsonAsync<Common.Contracts.RecipeDto>(Ct))!.Id;
        await SendAsync(_alice, HttpMethod.Put, $"{Existences}/{_red}");

        Assert.Equal(1, (await PostAsync<RecipePaintsAddedDto>(_alice, $"{Route}/from-recipes?recipeId={recipeId}")).Added);
        Assert.Equal(0, (await PostAsync<RecipePaintsAddedDto>(_alice, $"{Route}/from-recipes")).Added);
        Assert.Equal(_blue, Assert.Single((await ListAsync(_alice)).Items).PaintId);
        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(_bob, HttpMethod.Post, $"{Route}/from-recipes?recipeId={recipeId}"));
    }
}

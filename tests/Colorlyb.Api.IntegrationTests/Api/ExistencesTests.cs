using System.Net;
using System.Net.Http.Json;
using Colorlyb.Api.Features.Inventory;
using Colorlyb.Api.IntegrationTests.Database;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Colorlyb.Api.IntegrationTests.Api;

public sealed class ExistencesTests(DatabaseFixture database) : DatabaseTest(database)
{
    private const string Route = "/api/v1/users/me/inventory";
    private const string Favorites = "/api/v1/users/me/favorite-paints";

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
        _blue = UpsertPaint(BrandId("vallejo"), "Blue", (20, 30, 200));
    }

    private async Task<HttpStatusCode> SendAsync(HttpClient client, HttpMethod method, string path)
    {
        using var response = await client.SendAsync(new HttpRequestMessage(method, path), Ct);
        return response.StatusCode;
    }

    private Task<PaginatedInventory?> ListAsync(HttpClient client, string query = "") =>
        client.GetFromJsonAsync<PaginatedInventory>(Route + query, Ct);

    [Fact]
    public async Task A_row_shows_the_paints_category()
    {
        var white = UpsertPaint(BrandId("vallejo"), "White", (255, 255, 255), "70.951", category: "Model Color");
        await SendAsync(_alice, HttpMethod.Put, $"{Route}/{white}");
        await SendAsync(_alice, HttpMethod.Put, $"{Route}/{_blue}");

        var items = (await ListAsync(_alice))!.Items;

        Assert.Equal("Model Color", items.Single(item => item.PaintId == white).Category);
        Assert.Null(items.Single(item => item.PaintId == _blue).Category);
    }

    [Fact]
    public async Task A_paint_can_be_added_listed_with_what_a_row_shows_and_removed()
    {
        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(_alice, HttpMethod.Put, $"{Route}/{_red}"));

        var list = await ListAsync(_alice);
        var item = Assert.Single(list!.Items);
        Assert.Equal(1, list.Total);
        Assert.Equal((_red, "Red", "Citadel", "21-03", "#9A1115"), (item.PaintId, item.Name, item.Brand, item.BrandCode, item.HexCode));
        Assert.False(item.IsFavorite);
        Assert.Equal(DateTimeKind.Utc, item.AddedAt.Kind);

        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(_alice, HttpMethod.Delete, $"{Route}/{_red}"));
        Assert.Equal(0, (await ListAsync(_alice))!.Total);
    }

    [Fact]
    public async Task Adding_and_removing_twice_is_fine()
    {
        await SendAsync(_alice, HttpMethod.Put, $"{Route}/{_red}");
        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(_alice, HttpMethod.Put, $"{Route}/{_red}"));
        Assert.Equal(1, Count("UserPaintInventory WHERE UserId = 'alice'"));

        await SendAsync(_alice, HttpMethod.Delete, $"{Route}/{_red}");
        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(_alice, HttpMethod.Delete, $"{Route}/{_red}"));
    }

    [Fact]
    public async Task A_paint_is_one_pot_until_a_quantity_is_set_and_adding_again_keeps_the_count()
    {
        await SendAsync(_alice, HttpMethod.Put, $"{Route}/{_red}");
        Assert.Equal(1, (await ListAsync(_alice))!.Items.Single().Quantity);

        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(_alice, HttpMethod.Put, $"{Route}/{_red}?quantity=3"));
        Assert.Equal(3, (await ListAsync(_alice))!.Items.Single().Quantity);

        await SendAsync(_alice, HttpMethod.Put, $"{Route}/{_red}"); // scanning it again does not reset the count
        Assert.Equal(3, (await ListAsync(_alice))!.Items.Single().Quantity);

        await SendAsync(_alice, HttpMethod.Put, $"{Route}/{_blue}?quantity=2"); // a new paint can start with a count
        Assert.Equal([3, 2], (await ListAsync(_alice))!.Items.Select(i => i.Quantity).Order(Comparer<int>.Create((a, b) => b.CompareTo(a))));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(1000)]
    public async Task A_quantity_outside_1_to_999_is_rejected_and_changes_nothing(int quantity)
    {
        await SendAsync(_alice, HttpMethod.Put, $"{Route}/{_red}");

        Assert.Equal(HttpStatusCode.BadRequest, await SendAsync(_alice, HttpMethod.Put, $"{Route}/{_red}?quantity={quantity}"));
        Assert.Equal(1, (await ListAsync(_alice))!.Items.Single().Quantity);
    }

    [Fact]
    public async Task A_paint_that_does_not_exist_cannot_be_added()
    {
        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(_alice, HttpMethod.Put, $"{Route}/999999"));

        Admin.Execute($"UPDATE Paints SET IsDeleted = 1 WHERE Id = {_blue}");
        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(_alice, HttpMethod.Put, $"{Route}/{_blue}"));
        Assert.Equal(0, Count("UserPaintInventory"));
    }

    [Fact]
    public async Task Each_user_sees_and_changes_only_their_own_paints()
    {
        await SendAsync(_alice, HttpMethod.Put, $"{Route}/{_red}");
        await SendAsync(_bob, HttpMethod.Put, $"{Route}/{_blue}");

        await SendAsync(_bob, HttpMethod.Delete, $"{Route}/{_red}");

        Assert.Equal([_red], (await ListAsync(_alice))!.Items.Select(i => i.PaintId));
        Assert.Equal([_blue], (await ListAsync(_bob))!.Items.Select(i => i.PaintId));
    }

    [Fact]
    public async Task The_heart_is_the_favorite_and_removing_a_paint_keeps_it()
    {
        await SendAsync(_alice, HttpMethod.Put, $"{Route}/{_red}");
        await SendAsync(_alice, HttpMethod.Put, $"{Favorites}/{_red}");
        Assert.True((await ListAsync(_alice))!.Items[0].IsFavorite);

        await SendAsync(_alice, HttpMethod.Delete, $"{Route}/{_red}");

        Assert.Equal(1, Count("UserFavorites WHERE UserId = 'alice'"));
    }

    [Fact]
    public async Task A_discontinued_paint_stays_and_a_removed_one_drops_out()
    {
        await SendAsync(_alice, HttpMethod.Put, $"{Route}/{_red}");
        await SendAsync(_alice, HttpMethod.Put, $"{Route}/{_blue}");

        Admin.Execute($"UPDATE Paints SET IsDiscontinued = 1 WHERE Id = {_red}");
        Admin.Execute($"UPDATE Paints SET IsDeleted = 1 WHERE Id = {_blue}");

        var list = await ListAsync(_alice);
        Assert.Equal(1, list!.Total);
        Assert.True(Assert.Single(list.Items).IsDiscontinued);
    }

    [Fact]
    public async Task Newest_first_with_paging_and_the_total()
    {
        await SendAsync(_alice, HttpMethod.Put, $"{Route}/{_red}");
        await SendAsync(_alice, HttpMethod.Put, $"{Route}/{_blue}");

        var first = await ListAsync(_alice, "?skip=0&take=1");
        var past = await ListAsync(_alice, "?skip=5");

        Assert.Equal((2, _blue), (first!.Total, Assert.Single(first.Items).PaintId));
        Assert.Equal((2, 0), (past!.Total, past.Items.Count));
    }

    [Theory]
    [InlineData("take=0")]
    [InlineData("take=101")]
    [InlineData("skip=-1")]
    public async Task Rejects_a_page_out_of_range(string query) =>
        Assert.Equal(HttpStatusCode.BadRequest, await SendAsync(_alice, HttpMethod.Get, $"{Route}?{query}"));

    [Theory]
    [InlineData("GET", "")]
    [InlineData("PUT", "/1")]
    [InlineData("DELETE", "/1")]
    public async Task Needs_sign_in(string method, string path)
    {
        using var anonymous = _api.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync(anonymous, new HttpMethod(method), Route + path));
    }
}

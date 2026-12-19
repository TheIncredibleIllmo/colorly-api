using System.Net;
using System.Net.Http.Json;
using Colorly.Api.Features.Paints;
using Colorly.Api.IntegrationTests.Database;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Colorly.Api.IntegrationTests.Api;

public sealed class FavoritesTests(DatabaseFixture database) : DatabaseTest(database)
{
    private const string Route = "/api/v1/users/me/favorite-paints";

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
        _red = UpsertPaint(BrandId("citadel"), "Red", (154, 17, 21));
        _blue = UpsertPaint(BrandId("vallejo"), "Blue", (20, 30, 200));
    }

    private async Task<HttpStatusCode> SendAsync(HttpClient client, HttpMethod method, string path)
    {
        using var response = await client.SendAsync(new HttpRequestMessage(method, path), Ct);
        return response.StatusCode;
    }

    private Task<PaginatedPaints?> ListAsync(HttpClient client, string query = "") =>
        client.GetFromJsonAsync<PaginatedPaints>(Route + query, Ct);

    [Fact]
    public async Task A_paint_can_be_added_listed_and_removed()
    {
        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(_alice, HttpMethod.Put, $"{Route}/{_red}"));

        var added = await ListAsync(_alice);
        Assert.Equal(1, added!.Total);
        Assert.Equal(("Red", "Citadel"), (added.Items[0].Name, added.Items[0].Brand));

        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(_alice, HttpMethod.Delete, $"{Route}/{_red}"));
        Assert.Equal(0, (await ListAsync(_alice))!.Total);
    }

    [Fact]
    public async Task A_favorite_shows_the_paints_category()
    {
        var white = UpsertPaint(BrandId("vallejo"), "White", (255, 255, 255), "70.951", category: "Model Color");
        await SendAsync(_alice, HttpMethod.Put, $"{Route}/{white}");

        Assert.Equal("Model Color", Assert.Single((await ListAsync(_alice))!.Items).Category);
    }

    [Fact]
    public async Task A_favorite_says_whether_it_is_also_in_your_Existences()
    {
        await SendAsync(_alice, HttpMethod.Put, $"{Route}/{_red}");
        await SendAsync(_alice, HttpMethod.Put, $"{Route}/{_blue}");
        await SendAsync(_alice, HttpMethod.Put, $"/api/v1/users/me/inventory/{_blue}");

        var items = (await ListAsync(_alice, "?sort=name"))!.Items;

        Assert.Equal(["Blue", "Red"], items.Select(item => item.Name));
        Assert.Equal<bool?[]>([true, false], [.. items.Select(item => item.InExistences)]);
        Assert.All(items, item => Assert.True(item.IsFavorite));
    }

    [Fact]
    public async Task Adding_and_removing_twice_is_fine()
    {
        await SendAsync(_alice, HttpMethod.Put, $"{Route}/{_red}");
        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(_alice, HttpMethod.Put, $"{Route}/{_red}"));
        Assert.Equal(1, Count("UserFavorites WHERE UserId = 'alice'"));

        await SendAsync(_alice, HttpMethod.Delete, $"{Route}/{_red}");
        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(_alice, HttpMethod.Delete, $"{Route}/{_red}"));
        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(_alice, HttpMethod.Delete, $"{Route}/{int.MaxValue}"));
    }

    [Fact]
    public async Task A_paint_that_does_not_exist_cannot_be_added()
    {
        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(_alice, HttpMethod.Put, $"{Route}/999999"));

        Admin.Execute($"UPDATE Paints SET IsDeleted = 1 WHERE Id = {_blue}");
        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(_alice, HttpMethod.Put, $"{Route}/{_blue}"));
        Assert.Equal(0, Count("UserFavorites"));
    }

    [Fact]
    public async Task Each_user_sees_and_changes_only_their_own_favorites()
    {
        await SendAsync(_alice, HttpMethod.Put, $"{Route}/{_red}");
        await SendAsync(_bob, HttpMethod.Put, $"{Route}/{_blue}");

        await SendAsync(_bob, HttpMethod.Delete, $"{Route}/{_red}"); // not Bob's, so nothing to remove

        Assert.Equal([_red], (await ListAsync(_alice))!.Items.Select(p => p.Id));
        Assert.Equal([_blue], (await ListAsync(_bob))!.Items.Select(p => p.Id));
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

        Assert.Equal((2, _blue), (first!.Total, Assert.Single(first.Items).Id));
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

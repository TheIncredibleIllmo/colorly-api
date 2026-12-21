using System.Net;
using System.Net.Http.Json;
using Colorly.Api.Features.Paints;
using Colorly.Api.IntegrationTests.Database;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Colorly.Api.IntegrationTests.Api;

/// <summary>The catalog list's sortable columns (Admin > Paints): any order can be turned round, and the first barcode is listed.</summary>
public sealed class PaintListSortTests(DatabaseFixture database) : DatabaseTest(database)
{
    private readonly DatabaseFixture _database = database;
    private WebApplicationFactory<Program> _api = null!;
    private HttpClient _client = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _api = ApiFactory.Create(_database.AppConnectionString, "Production");
        _client = _api.CreateClient();
        UpsertPaint(BrandId("vallejo"), "Bravo", (200, 30, 30), code: "70.002", barcode: "8429551709514");
        UpsertPaint(BrandId("vallejo"), "Alpha", (30, 200, 30), code: "70.003", barcode: "4006381333931");
        UpsertPaint(BrandId("citadel"), "Charlie", (30, 30, 200), code: "21-01");
    }

    public override async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _api.DisposeAsync();
        await base.DisposeAsync();
    }

    private async Task<List<string>> NamesAsync(string query) =>
        (await _client.GetFromJsonAsync<PaginatedPaints>($"/api/v1/paints?{query}", Ct))!.Items.Select(paint => paint.Name).ToList();

    [Fact]
    public async Task Sorts_by_name_and_turns_the_order_round()
    {
        Assert.Equal(["Alpha", "Bravo", "Charlie"], await NamesAsync("sort=name"));
        Assert.Equal(["Charlie", "Bravo", "Alpha"], await NamesAsync("sort=name&reverse=true"));
    }

    [Fact]
    public async Task Sorts_by_brand_then_reverses_it()
    {
        Assert.Equal("Citadel", (await _client.GetFromJsonAsync<PaginatedPaints>("/api/v1/paints?sort=brand", Ct))!.Items[0].Brand);
        Assert.Equal("Vallejo", (await _client.GetFromJsonAsync<PaginatedPaints>("/api/v1/paints?sort=brand&reverse=true", Ct))!.Items[0].Brand);
    }

    [Fact]
    public async Task Sorts_by_the_first_barcode_with_paints_that_have_none_first_and_reverses_it()
    {
        Assert.Equal(["Charlie", "Alpha", "Bravo"], await NamesAsync("sort=barcode"));
        Assert.Equal(["Bravo", "Alpha", "Charlie"], await NamesAsync("sort=barcode&reverse=true"));
    }

    [Fact]
    public async Task Sorts_by_code_within_the_catalog_and_reverses_it()
    {
        Assert.Equal(["Charlie", "Bravo", "Alpha"], await NamesAsync("sort=code"));
        Assert.Equal(["Alpha", "Bravo", "Charlie"], await NamesAsync("sort=code&reverse=true"));
    }

    [Fact]
    public async Task Sorts_by_category_and_reverses_it()
    {
        UpsertPaint(BrandId("vallejo"), "Zulu", (90, 90, 90), code: "70.900", category: "Auxiliary");
        UpsertPaint(BrandId("vallejo"), "Yankee", (80, 80, 80), code: "70.901", category: "Model Color");

        var names = await NamesAsync("sort=category");
        Assert.True(names.IndexOf("Zulu") < names.IndexOf("Yankee"));
        names = await NamesAsync("sort=category&reverse=true");
        Assert.True(names.IndexOf("Yankee") < names.IndexOf("Zulu"));
    }

    [Fact]
    public async Task Lists_the_barcode_of_the_first_bottle()
    {
        var page = await _client.GetFromJsonAsync<PaginatedPaints>("/api/v1/paints?sort=name", Ct);

        Assert.Equal(["4006381333931", "8429551709514", null], page!.Items.Select(paint => paint.Barcode));
    }

    [Fact]
    public async Task Refuses_a_sort_it_does_not_know() =>
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync("/api/v1/paints?sort=sideways", Ct)).StatusCode);
}

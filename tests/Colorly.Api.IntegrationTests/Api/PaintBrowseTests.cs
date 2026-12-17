using System.Net;
using System.Net.Http.Json;
using System.Text;
using Colorly.Api.Common.Contracts;
using Colorly.Api.Features.Paints;
using Colorly.Api.IntegrationTests.Database;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Colorly.Api.IntegrationTests.Api;

public sealed class PaintBrowseTests(DatabaseFixture database) : DatabaseTest(database)
{
    private readonly DatabaseFixture _database = database;
    private WebApplicationFactory<Program> _api = null!;
    private HttpClient _client = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        // Reading the catalog is not Admin-only, so it must work outside Development.
        _api = ApiFactory.Create(_database.AppConnectionString, "Production");
        _client = _api.CreateClient();
    }

    [Fact]
    public async Task Lists_a_page_with_the_total()
    {
        var citadel = BrandId("citadel");
        var ids = new[] { "One", "Two", "Three" }.Select(name => UpsertPaint(citadel, name, (10, 20, 30))).ToList();
        UpsertPaint(BrandId("vallejo"), "Other brand", (10, 20, 30));

        var page = await _client.GetFromJsonAsync<PaginatedPaints>("/api/v1/paints?brand=citadel&skip=1&take=1", Ct);
        var all = await _client.GetFromJsonAsync<PaginatedPaints>("/api/v1/paints", Ct);
        var past = await _client.GetFromJsonAsync<PaginatedPaints>("/api/v1/paints?skip=50", Ct);

        Assert.Equal(3, page!.Total);
        Assert.Equal((ids[1], "Citadel"), (Assert.Single(page.Items).Id, page.Items[0].Brand));
        Assert.Equal((4, 4), (all!.Total, all.Items.Count));
        Assert.Equal((4, 0), (past!.Total, past.Items.Count));
    }

    [Theory]
    [InlineData("take=0")]
    [InlineData("take=101")]
    [InlineData("skip=-1")]
    public async Task Rejects_a_page_out_of_range(string query)
    {
        using var response = await _client.GetAsync($"/api/v1/paints?{query}", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Shows_a_paint_with_the_three_closest_from_other_brands()
    {
        var citadel = BrandId("citadel");
        var red = UpsertPaint(citadel, "Red", (154, 17, 21));
        UpsertPaint(citadel, "Same brand, same color", (154, 17, 21));
        var close = UpsertPaint(BrandId("vallejo"), "Close red", (150, 20, 25));
        var orange = UpsertPaint(BrandId("ak"), "Orange", (220, 110, 20));
        UpsertPaint(BrandId("vallejo"), "Blue", (20, 30, 200));
        UpsertPaint(BrandId("ak"), "Green", (20, 160, 40));

        var paint = await _client.GetFromJsonAsync<PaintDetailDto>($"/api/v1/paints/{red}", Ct);

        Assert.Equal(("Red", "#9A1115"), (paint!.Name, paint.HexCode));
        Assert.Equal(3, paint.TopEquivalencies.Count);
        Assert.Equal([close, orange], paint.TopEquivalencies.Take(2).Select(e => e.PaintId));
        Assert.All(paint.TopEquivalencies, e => Assert.NotEqual("Citadel", e.Brand));
        var first = paint.TopEquivalencies[0];
        Assert.Equal(("Vallejo", "Close red", "#961419"), (first.Brand, first.Name, first.HexCode));
    }

    [Fact]
    public async Task Matches_a_photographed_color_across_all_brands()
    {
        var red = UpsertPaint(BrandId("citadel"), "Red", (154, 17, 21));
        for (var i = 0; i < 11; i++)
            UpsertPaint(BrandId("vallejo"), $"Shade {i}", (20, 30, 100 + i * 10));

        using var response = await _client.PostAsJsonAsync("/api/v1/paints/match-color", new { r = 154, g = 17, b = 21 }, Ct);
        var matches = await response.Content.ReadFromJsonAsync<List<PaintMatchDto>>(Ct);

        Assert.Equal(10, matches!.Count);
        Assert.Equal((red, "Imperceptible", 100), (matches[0].PaintId, matches[0].MatchQuality, matches[0].Confidence));
        Assert.Equal(matches.OrderBy(m => m.DeltaE).Select(m => m.PaintId), matches.Select(m => m.PaintId));
    }

    [Theory]
    [InlineData("""{ "r": 256, "g": 0, "b": 0 }""")]
    [InlineData("""{ "r": 0, "g": -1, "b": 0 }""")]
    [InlineData("""{ "r": 0, "g": 0 }""")]
    public async Task Rejects_a_color_that_is_out_of_range_or_incomplete(string body)
    {
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await _client.PostAsync("/api/v1/paints/match-color", content, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_removed_paint_is_not_found()
    {
        var id = UpsertPaint(BrandId("citadel"), "Gone", (1, 2, 3));
        await Admin.ExecuteAsync("UPDATE Paints SET IsDeleted = 1");

        using var response = await _client.GetAsync($"/api/v1/paints/{id}", Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}

using System.Net;
using System.Net.Http.Json;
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
    public async Task Shows_a_paint_with_its_closest_matches()
    {
        var red = UpsertPaint(BrandId("citadel"), "Red", (154, 17, 21));
        var close = UpsertPaint(BrandId("vallejo"), "Close red", (150, 20, 25));
        await Admin.ExecuteAsync(
            "INSERT INTO PaintEquivalencies (SourcePaintId, EquivalentPaintId, DeltaE) VALUES (@red, @close, 1.5)", new { red, close });

        var paint = await _client.GetFromJsonAsync<PaintDetailDto>($"/api/v1/paints/{red}", Ct);

        Assert.Equal(("Red", "#9A1115"), (paint!.Name, paint.HexCode));
        Assert.Equal(new PaintEquivalencyDto(close, "Close red", "Vallejo", 85), Assert.Single(paint.TopEquivalencies));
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

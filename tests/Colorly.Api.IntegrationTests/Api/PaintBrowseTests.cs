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
    private HttpClient _alice = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        // Reading the catalog is not Admin-only, so it must work outside Development.
        _api = ApiFactory.Create(_database.AppConnectionString, "Production");
        _client = _api.CreateClient();
        _alice = _api.CreateClient().SignInAs("alice"); // matching a color needs a sign-in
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
        // Paints without a brand code are listed by name: One, Three, Two.
        Assert.Equal((ids[2], "Citadel"), (Assert.Single(page.Items).Id, page.Items[0].Brand));
        Assert.Equal((4, 4), (all!.Total, all.Items.Count));
        Assert.Equal((4, 0), (past!.Total, past.Items.Count));
    }

    [Fact]
    public async Task Filters_by_category_within_a_brand_and_shows_it_on_every_paint()
    {
        var vallejo = BrandId("vallejo");
        var model = UpsertPaint(vallejo, "White", (255, 255, 255), "70.951", category: "Model Color");
        UpsertPaint(vallejo, "Black", (0, 0, 0), "70.950", category: "Model Color");
        var game = UpsertPaint(vallejo, "White", (250, 250, 250), "72.001", category: "Game Color");
        UpsertPaint(BrandId("citadel"), "Base white", (240, 240, 240), "21-01", category: "Base");
        UpsertPaint(BrandId("ak"), "Uncategorized", (1, 2, 3));

        var models = await _client.GetFromJsonAsync<PaginatedPaints>("/api/v1/paints?brand=vallejo&category=Model%20Color", Ct);
        var games = await _client.GetFromJsonAsync<PaginatedPaints>("/api/v1/paints?category=game%20color", Ct);
        var none = await _client.GetFromJsonAsync<PaginatedPaints>("/api/v1/paints?category=Inks", Ct);
        var blank = await _client.GetFromJsonAsync<PaginatedPaints>("/api/v1/paints?category=%20%20", Ct);
        var wrongBrand = await _client.GetFromJsonAsync<PaginatedPaints>("/api/v1/paints?brand=citadel&category=Model%20Color", Ct);

        Assert.Equal(2, models!.Total);
        Assert.All(models.Items, paint => Assert.Equal("Model Color", paint.Category));
        Assert.Equal((1, game), (games!.Total, Assert.Single(games.Items).Id));
        Assert.Equal(0, none!.Total);
        Assert.Equal(5, blank!.Total); // a blank filter is no filter
        Assert.Equal(0, wrongBrand!.Total);
        Assert.Equal(model, (await _client.GetFromJsonAsync<PaintDetailDto>($"/api/v1/paints/{model}", Ct))!.Id);
        Assert.Equal("Model Color", (await _client.GetFromJsonAsync<PaintDetailDto>($"/api/v1/paints/{model}", Ct))!.Category);
    }

    [Fact]
    public async Task Rejects_a_category_longer_than_the_column()
    {
        using var response = await _client.GetAsync($"/api/v1/paints?category={new string('c', 65)}", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Equivalents_and_color_matches_name_the_category_so_two_whites_can_be_told_apart()
    {
        var red = UpsertPaint(BrandId("citadel"), "Red", (154, 17, 21));
        UpsertPaint(BrandId("vallejo"), "Red", (150, 20, 25), "70.947", category: "Model Color");

        var detail = await _client.GetFromJsonAsync<PaintDetailDto>($"/api/v1/paints/{red}", Ct);
        using var response = await _alice.PostAsJsonAsync("/api/v1/paints/match-color", new { r = 150, g = 20, b = 25 }, Ct);
        var matches = await response.Content.ReadFromJsonAsync<List<PaintMatchDto>>(Ct);

        Assert.Equal("Model Color", Assert.Single(detail!.TopEquivalencies).Category);
        Assert.Equal("Model Color", matches![0].Category);
        Assert.Null(matches.Single(match => match.Brand == "Citadel").Category);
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
    public async Task Shows_at_most_the_five_closest_from_other_brands_best_first()
    {
        var red = UpsertPaint(BrandId("citadel"), "Red", (154, 17, 21));
        var others = Enumerable.Range(1, 7)
            .Select(step => UpsertPaint(BrandId(step % 2 == 0 ? "vallejo" : "ak"), $"Red {step}", (154 + step * 4, 17 + step * 3, 21)))
            .ToList();

        var paint = await _client.GetFromJsonAsync<PaintDetailDto>($"/api/v1/paints/{red}", Ct);

        Assert.Equal(5, paint!.TopEquivalencies.Count);
        Assert.Equal(others.Take(5), paint.TopEquivalencies.Select(e => e.PaintId)); // the nearest colors, nearest first
    }

    [Fact]
    public async Task Shows_a_paint_with_the_closest_from_other_brands()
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
        Assert.Equal(4, paint.TopEquivalencies.Count); // every other-brand paint, the same-brand one left out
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

        using var response = await _alice.PostAsJsonAsync("/api/v1/paints/match-color", new { r = 154, g = 17, b = 21 }, Ct);
        var matches = await response.Content.ReadFromJsonAsync<List<PaintMatchDto>>(Ct);

        Assert.Equal(10, matches!.Count);
        Assert.Equal((red, "Imperceptible", 100), (matches[0].PaintId, matches[0].MatchQuality, matches[0].Confidence));
        Assert.Equal(matches.OrderBy(m => m.DeltaE).Select(m => m.PaintId), matches.Select(m => m.PaintId));
    }

    [Fact]
    public async Task The_21st_color_match_in_a_minute_is_429_for_that_caller_only()
    {
        UpsertPaint(BrandId("vallejo"), "Red", (150, 20, 25));
        var color = new { r = 150, g = 20, b = 25 };

        for (var i = 0; i < 20; i++)
        {
            using var ok = await _alice.PostAsJsonAsync("/api/v1/paints/match-color", color, Ct);
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        }
        using var limited = await _alice.PostAsJsonAsync("/api/v1/paints/match-color", color, Ct);
        using var bob = _api.CreateClient().SignInAs("bob");
        using var other = await bob.PostAsJsonAsync("/api/v1/paints/match-color", color, Ct);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
    }

    [Theory]
    [InlineData("""{ "r": 256, "g": 0, "b": 0 }""")]
    [InlineData("""{ "r": 0, "g": -1, "b": 0 }""")]
    [InlineData("""{ "r": 0, "g": 0 }""")]
    public async Task Rejects_a_color_that_is_out_of_range_or_incomplete(string body)
    {
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await _alice.PostAsync("/api/v1/paints/match-color", content, Ct);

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

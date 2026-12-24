using System.Net;
using System.Net.Http.Json;
using Colorly.Api.Common.Contracts;
using Colorly.Api.Features.Paints;
using Colorly.Api.IntegrationTests.Database;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Colorly.Api.IntegrationTests.Api;

/// <summary>Harmonies, mixes from your own paints, the predicted color of a recipe, and the marks on matches.</summary>
public sealed class ColorIdeasTests(DatabaseFixture database) : DatabaseTest(database)
{
    private readonly DatabaseFixture _database = database;
    private WebApplicationFactory<Program> _api = null!;
    private HttpClient _alice = null!;
    private HttpClient _visitor = null!;
    private int _blue, _yellow, _green;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _api = ApiFactory.Create(_database.AppConnectionString, "Production");
        _alice = _api.CreateClient().SignInAs("alice");
        _visitor = _api.CreateClient();
        _blue = UpsertPaint(BrandId("citadel"), "Blue", (0, 90, 190), category: "Base");
        _yellow = UpsertPaint(BrandId("vallejo"), "Yellow", (250, 210, 0), category: "Model Color");
        _green = UpsertPaint(BrandId("vallejo"), "Green", (60, 140, 60), category: "Model Color");
    }

    public override async ValueTask DisposeAsync()
    {
        _alice.Dispose();
        _visitor.Dispose();
        await _api.DisposeAsync();
        await base.DisposeAsync();
    }

    private Task OwnAsync(int paintId) => _alice.PutAsync($"/api/v1/users/me/inventory/{paintId}", null, Ct);

    private async Task<MixSuggestionsDto> MixesAsync(int r, int g, int b)
    {
        using var response = await _alice.PostAsJsonAsync("/api/v1/paints/suggest-mixes", new { r, g, b }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<MixSuggestionsDto>(Ct))!;
    }

    [Fact]
    public async Task Harmonies_never_offer_the_paint_itself_and_owned_looks_only_in_Existences()
    {
        await OwnAsync(_yellow);

        var all = (await _visitor.GetFromJsonAsync<List<HarmonyDto>>($"/api/v1/paints/{_blue}/harmonies", Ct))!;
        Assert.Equal(["Shadow", "Highlight", "Complementary", "Triadic", "Triadic"], all.Select(h => h.Kind));
        Assert.All(all, h => Assert.DoesNotContain(h.Matches, match => match.PaintId == _blue));
        Assert.All(all, h => Assert.All(h.Matches, match => Assert.Null(match.InExistences)));

        var mine = (await _alice.GetFromJsonAsync<List<HarmonyDto>>($"/api/v1/paints/{_blue}/harmonies?owned=true", Ct))!;
        Assert.All(mine, h => Assert.Equal(_yellow, Assert.Single(h.Matches).PaintId));

        using var signedOut = await _visitor.GetAsync($"/api/v1/paints/{_blue}/harmonies?owned=true", Ct);
        using var unknown = await _visitor.GetAsync("/api/v1/paints/999999/harmonies", Ct);
        Assert.Equal([HttpStatusCode.Unauthorized, HttpStatusCode.NotFound], [signedOut.StatusCode, unknown.StatusCode]);
    }

    [Fact]
    public async Task Each_color_of_a_palette_gets_its_own_closest_paints()
    {
        await OwnAsync(_yellow);

        async Task<List<ColorMatchesDto>> MatchAsync(object body)
        {
            using var response = await _alice.PostAsJsonAsync("/api/v1/paints/match-colors", body, Ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<List<ColorMatchesDto>>(Ct))!;
        }

        string[] colors = ["#005abe", "#3C8C3C"];
        var all = await MatchAsync(new { colors, take = 1 });
        Assert.Equal([("#005ABE", _blue), ("#3C8C3C", _green)], all.Select(match => (match.HexCode, Assert.Single(match.Matches).PaintId)));

        var mine = await MatchAsync(new { colors, ownedOnly = true });
        Assert.All(mine, match => Assert.Equal((_yellow, true), (Assert.Single(match.Matches).PaintId, match.Matches[0].InExistences)));

        var oneBrand = await MatchAsync(new { colors, brandId = BrandId("citadel") });
        Assert.All(oneBrand, match => Assert.Equal(_blue, Assert.Single(match.Matches).PaintId));
    }

    [Fact]
    public async Task A_palette_needs_sign_in_and_real_colors()
    {
        using var signedOut = await _visitor.PostAsJsonAsync("/api/v1/paints/match-colors", new { colors = new[] { "#005ABE" } }, Ct);
        using var wrong = await _alice.PostAsJsonAsync("/api/v1/paints/match-colors", new { colors = new[] { "blue" } }, Ct);

        Assert.Equal([HttpStatusCode.Unauthorized, HttpStatusCode.BadRequest], [signedOut.StatusCode, wrong.StatusCode]);
    }

    [Fact]
    public async Task A_mix_is_offered_only_when_it_comes_closer_than_one_paint()
    {
        var nothing = await MixesAsync(60, 140, 60);
        Assert.Null(nothing.Single);
        Assert.Empty(nothing.Mixes);

        await OwnAsync(_blue);
        await OwnAsync(_yellow);
        var mixed = await MixesAsync(60, 140, 60);
        var mix = Assert.Single(mixed.Mixes);
        Assert.True(mix.DeltaE < mixed.Single!.DeltaE);
        Assert.Equal([_blue, _yellow], mix.Paints.Select(paint => paint.PaintId).Order());
        Assert.Equal(1m, mix.Paints.Sum(paint => paint.Ratio));

        await OwnAsync(_green);
        var exact = await MixesAsync(60, 140, 60);
        Assert.Equal(_green, exact.Single!.PaintId);
        Assert.Empty(exact.Mixes);
    }

    [Fact]
    public async Task Mixes_need_sign_in_and_a_real_color()
    {
        using var signedOut = await _visitor.PostAsJsonAsync("/api/v1/paints/suggest-mixes", new { r = 1, g = 1, b = 1 }, Ct);
        using var wrong = await _alice.PostAsJsonAsync("/api/v1/paints/suggest-mixes", new { r = 256, g = 1, b = 1 }, Ct);

        Assert.Equal([HttpStatusCode.Unauthorized, HttpStatusCode.BadRequest], [signedOut.StatusCode, wrong.StatusCode]);
    }

    [Fact]
    public async Task Matches_and_similar_paints_say_what_a_signed_in_caller_owns()
    {
        await OwnAsync(_green);
        await _alice.PutAsync($"/api/v1/users/me/favorite-paints/{_green}", null, Ct);

        async Task<PaintMatchDto> MatchAsync(HttpClient client)
        {
            using var response = await client.PostAsJsonAsync("/api/v1/paints/match-color", new { r = 60, g = 140, b = 60 }, Ct);
            return (await response.Content.ReadFromJsonAsync<List<PaintMatchDto>>(Ct))![0];
        }

        var mine = await MatchAsync(_alice);
        Assert.Equal((_green, true, true), (mine.PaintId, mine.IsFavorite, mine.InExistences));

        var detail = await _alice.GetFromJsonAsync<PaintDetailDto>($"/api/v1/paints/{_blue}", Ct);
        Assert.True(detail!.TopEquivalencies.Single(match => match.PaintId == _green).InExistences);
        Assert.False(detail.TopEquivalencies.Single(match => match.PaintId == _yellow).InExistences);
        var visitors = await _visitor.GetFromJsonAsync<PaintDetailDto>($"/api/v1/paints/{_blue}", Ct);
        Assert.All(visitors!.TopEquivalencies, match => Assert.Equal((null, null), (match.IsFavorite, match.InExistences)));
    }

    [Fact]
    public async Task Matching_a_color_and_mixing_paints_need_a_sign_in()
    {
        using var match = await _visitor.PostAsJsonAsync("/api/v1/paints/match-color", new { r = 1, g = 1, b = 1 }, Ct);
        using var mix = await _visitor.PostAsJsonAsync("/api/v1/paints/mix", MixOf((_blue, 1), (_yellow, 1)), Ct);

        Assert.Equal([HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized], [match.StatusCode, mix.StatusCode]);
    }

    private static object MixOf(params (int PaintId, int Parts)[] paints) =>
        new { paints = paints.Select(part => new { paintId = part.PaintId, parts = part.Parts }) };

    [Fact]
    public async Task Paints_combined_give_an_estimated_color_and_the_paints_closest_to_it()
    {
        using var response = await _alice.PostAsJsonAsync("/api/v1/paints/mix", MixOf((_blue, 2), (_yellow, 1)), Ct);
        var mix = (await response.Content.ReadFromJsonAsync<MixResultDto>(Ct))!;

        Assert.Matches("^#[0-9A-F]{6}$", mix.HexCode);
        Assert.Equal(_green, mix.Closest[0].PaintId); // blue and yellow give green
        Assert.Equal(3, mix.Closest.Count);
    }

    [Fact]
    public async Task A_paint_that_is_unknown_or_has_no_color_cannot_be_mixed()
    {
        var varnish = UpsertPaint(BrandId("vallejo"), "Varnish", (0, 0, 0));
        Admin.Execute("UPDATE Paints SET RgbR = NULL, RgbG = NULL, RgbB = NULL, LabL = NULL, LabA = NULL, LabB = NULL, HexCode = NULL WHERE Id = @varnish", new { varnish });

        foreach (var other in new[] { varnish, 999999 })
        {
            using var response = await _alice.PostAsJsonAsync("/api/v1/paints/mix", MixOf((_blue, 1), (other, 1)), Ct);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
    }

    [Fact]
    public async Task A_recipe_predicts_its_color_and_says_which_paints_you_own()
    {
        await OwnAsync(_blue);
        using var response = await _alice.PostAsJsonAsync("/api/v1/recipes", new
        {
            name = "Green",
            ingredients = new[] { new { paintId = _blue, ratio = 0.5m, order = 1 }, new { paintId = _yellow, ratio = 0.5m, order = 2 } }
        }, Ct);
        var recipe = (await response.Content.ReadFromJsonAsync<RecipeDto>(Ct))!;

        Assert.Matches("^#[0-9A-F]{6}$", recipe.PredictedHex);
        Assert.Equal([true, false], recipe.Ingredients.Select(ingredient => ingredient.InExistences));

        await Admin.ExecuteAsync("UPDATE Paints SET IsDeleted = 1 WHERE Id = @_yellow", new { _yellow });
        Assert.Null((await _alice.GetFromJsonAsync<RecipeDto>($"/api/v1/recipes/{recipe.Id}", Ct))!.PredictedHex);
    }
}

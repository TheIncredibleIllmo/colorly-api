using System.Net;
using System.Net.Http.Json;
using Colorly.Api.Common.Contracts;
using Colorly.Api.IntegrationTests.Database;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Colorly.Api.IntegrationTests.Api;

public sealed class LookupTests(DatabaseFixture database) : DatabaseTest(database)
{
    private const string Route = "/api/v1/paints/lookup";
    private const string Barcode = "8429551709514"; // a valid EAN-13

    private readonly DatabaseFixture _database = database;
    private WebApplicationFactory<Program> _api = null!;
    private HttpClient _alice = null!;
    private HttpClient _bob = null!;
    private HttpClient _anonymous = null!;
    private int _white, _vallejoBrand, _citadelBrand;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _api = ApiFactory.Create(_database.AppConnectionString, "Production");
        _alice = _api.CreateClient().SignInAs("alice");
        _bob = _api.CreateClient().SignInAs("bob");
        _anonymous = _api.CreateClient();
        (_vallejoBrand, _citadelBrand) = (BrandId("vallejo"), BrandId("citadel"));
        _white = UpsertPaint(_vallejoBrand, "White", (255, 255, 255), code: "70.951", barcode: Barcode);
    }

    private async Task<(HttpStatusCode Status, List<PaintScanResultDto> Paints)> GetAsync(HttpClient client, string query)
    {
        using var response = await client.GetAsync($"{Route}?{query}", Ct);
        var paints = response.StatusCode == HttpStatusCode.OK
            ? await response.Content.ReadFromJsonAsync<List<PaintScanResultDto>>(Ct) ?? []
            : [];
        return (response.StatusCode, paints);
    }

    [Theory]
    [InlineData("8429551709514")]
    [InlineData(" 8429551709514 ")] // as scanned, with spaces around it
    public async Task A_known_barcode_finds_the_paint(string scanned)
    {
        var (status, paints) = await GetAsync(_bob, $"barcode={Uri.EscapeDataString(scanned)}");

        Assert.Equal((HttpStatusCode.OK, _white), (status, Assert.Single(paints).Id));
    }

    [Fact]
    public async Task A_upc_a_finds_the_paint_stored_as_ean_13()
    {
        // 036000291452 is a valid UPC-A; it is stored as 0036000291452.
        var upc = UpsertPaint(_citadelBrand, "Mephiston Red", (154, 17, 21), code: "21-03", barcode: "0036000291452");

        var (status, paints) = await GetAsync(_bob, "barcode=036000291452");

        Assert.Equal((HttpStatusCode.OK, upc), (status, Assert.Single(paints).Id));
    }

    [Fact]
    public async Task The_result_carries_the_paints_category_so_two_whites_can_be_told_apart()
    {
        var game = UpsertPaint(_vallejoBrand, "White", (250, 250, 250), code: "72.001", barcode: "4006381333931", category: "Model Color");

        var byBarcode = Assert.Single((await GetAsync(_bob, "barcode=4006381333931")).Paints);
        var byCode = Assert.Single((await GetAsync(_bob, $"brandId={_vallejoBrand}&code=72001")).Paints);

        Assert.Equal((game, "Model Color"), (byBarcode.Id, byBarcode.Category));
        Assert.Equal("Model Color", byCode.Category);
        Assert.Null(Assert.Single((await GetAsync(_bob, $"barcode={Barcode}")).Paints).Category); // the first one has none
    }

    [Fact]
    public async Task A_primer_found_by_the_barcode_or_the_printed_code_of_a_bottle_says_which_bottle()
    {
        var primer = UpsertPaint(_vallejoBrand, "Black Primer", (0, 0, 0), code: "70.602", barcode: "8429551706025", volumeMl: 17);
        UpsertPaint(_vallejoBrand, "Black Primer", (0, 0, 0), code: "70.602", barcode: "8429551736022", volumeMl: 60, packageCode: "73.602");

        var byBarcode = Assert.Single((await GetAsync(_bob, "barcode=8429551736022")).Paints);
        var byPrinted = Assert.Single((await GetAsync(_bob, $"brandId={_vallejoBrand}&code=73.602")).Paints);
        var byOwn = Assert.Single((await GetAsync(_bob, $"brandId={_vallejoBrand}&code=70.602")).Paints);

        Assert.Equal((primer, 60m, "73.602"), (byBarcode.Id, byBarcode.MatchedVolumeMl, byBarcode.MatchedPackageCode));
        Assert.Equal((primer, 60m), (byPrinted.Id, byPrinted.MatchedVolumeMl));
        Assert.Equal((primer, (decimal?)null), (byOwn.Id, byOwn.MatchedVolumeMl));
    }

    [Fact]
    public async Task The_result_carries_the_whole_paint()
    {
        var (_, paints) = await GetAsync(_bob, $"barcode={Barcode}");

        var paint = Assert.Single(paints);
        Assert.Equal(("White", "Vallejo", "70.951", "#FFFFFF"), (paint.Name, paint.Brand, paint.BrandCode, paint.HexCode));
    }

    [Fact]
    public async Task An_unknown_barcode_is_404_and_a_bad_one_is_400()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(_bob, "barcode=4006381333931")).Status); // valid, not in the catalog
        Assert.Equal(HttpStatusCode.BadRequest, (await GetAsync(_bob, "barcode=8429551709515")).Status); // wrong check digit
        Assert.Equal(HttpStatusCode.BadRequest, (await GetAsync(_bob, "barcode=abc")).Status);
    }

    [Fact]
    public async Task A_removed_paint_is_not_found_and_a_discontinued_one_is()
    {
        Admin.Execute($"UPDATE Paints SET IsDiscontinued = 1 WHERE Id = {_white}");
        var (status, paints) = await GetAsync(_bob, $"barcode={Barcode}");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.True(Assert.Single(paints).IsDiscontinued);

        Admin.Execute($"UPDATE Paints SET IsDeleted = 1 WHERE Id = {_white}");
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(_bob, $"barcode={Barcode}")).Status);
    }

    [Fact]
    public async Task A_signed_in_caller_learns_whether_they_own_the_paint()
    {
        await _alice.PutAsync($"/api/v1/users/me/inventory/{_white}", null, Ct);

        Assert.True(Assert.Single((await GetAsync(_alice, $"barcode={Barcode}")).Paints).IsInInventory);
        Assert.False(Assert.Single((await GetAsync(_bob, $"barcode={Barcode}")).Paints).IsInInventory);
        Assert.True(Assert.Single((await GetAsync(_alice, $"brandId={_vallejoBrand}&code=70951")).Paints).IsInInventory);
    }

    [Fact]
    public async Task A_scan_says_how_many_pots_the_caller_owns_so_another_one_can_be_added()
    {
        await _alice.PutAsync($"/api/v1/users/me/inventory/{_white}?quantity=3", null, Ct);

        Assert.Equal(3, Assert.Single((await GetAsync(_alice, $"barcode={Barcode}")).Paints).Quantity);
        Assert.Equal(3, Assert.Single((await GetAsync(_alice, $"brandId={_vallejoBrand}&code=70951")).Paints).Quantity);
        Assert.Equal(0, Assert.Single((await GetAsync(_bob, $"barcode={Barcode}")).Paints).Quantity);
    }

    [Theory]
    [InlineData("70.951")]
    [InlineData("70951")]
    [InlineData("70 951")]
    [InlineData("70-951")]
    public async Task A_typed_code_matches_however_it_is_punctuated(string typed)
    {
        var (status, paints) = await GetAsync(_bob, $"brandId={_vallejoBrand}&code={Uri.EscapeDataString(typed)}");

        Assert.Equal((HttpStatusCode.OK, _white), (status, Assert.Single(paints).Id));
    }

    [Fact]
    public async Task A_code_with_no_match_is_an_empty_list_not_404()
    {
        var (status, paints) = await GetAsync(_bob, $"brandId={_vallejoBrand}&code=99999");

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Empty(paints);
    }

    [Fact]
    public async Task The_brand_narrows_a_code_two_brands_share()
    {
        var other = UpsertPaint(_citadelBrand, "Corax White", (240, 240, 240), code: "70-951");

        var (_, vallejo) = await GetAsync(_bob, $"brandId={_vallejoBrand}&code=70951");
        var (_, citadel) = await GetAsync(_bob, $"brandId={_citadelBrand}&code=70951");

        Assert.Equal(_white, Assert.Single(vallejo).Id);
        Assert.Equal(other, Assert.Single(citadel).Id);
    }

    [Theory]
    [InlineData("")]                                   // neither mode
    [InlineData("barcode=8429551709514&code=70951")]   // both modes
    [InlineData("barcode=8429551709514&brandId=1")]
    [InlineData("code=70951")]                         // a code without a brand
    [InlineData("brandId=1")]                          // a brand without a code
    [InlineData("brandId=1&code=...")]                 // nothing to match
    [InlineData("brandId=0&code=70951")]
    public async Task Rejects_a_request_that_is_not_exactly_one_mode(string query) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await GetAsync(_bob, query)).Status);

    [Fact]
    public async Task Only_a_signed_in_user_can_look_up_a_paint()
    {
        using var service = _api.CreateClient().SignInAs("some-service", scope: null);

        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync(_anonymous, $"barcode={Barcode}")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(service, $"barcode={Barcode}")).Status);
    }

    [Fact]
    public async Task An_older_barcode_of_the_same_bottle_finds_the_paint_too()
    {
        UpsertPaint(_vallejoBrand, "White", (255, 255, 255), code: "70.951", barcode: "4006381333931", volumeMl: 17);
        UpsertPaint(_vallejoBrand, "White", (255, 255, 255), code: "70.951", barcode: "5011921187126", volumeMl: 17);

        foreach (var barcode in new[] { Barcode, "4006381333931", "5011921187126" })
            Assert.Equal(_white, Assert.Single((await GetAsync(_bob, $"barcode={barcode}")).Paints).Id);
    }
}

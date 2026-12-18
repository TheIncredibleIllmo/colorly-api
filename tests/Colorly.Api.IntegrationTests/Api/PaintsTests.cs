using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Colorly.Api.Common.Contracts;
using Colorly.Api.IntegrationTests.Database;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Colorly.Api.IntegrationTests.Api;

public sealed class PaintsTests(DatabaseFixture database) : DatabaseTest(database)
{
    private readonly DatabaseFixture _database = database;
    private WebApplicationFactory<Program> _api = null!;
    private HttpClient _client = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _api = ApiFactory.Create(_database.AppConnectionString);
        _client = _api.CreateClient().SignInAsAdmin();
    }

    private Dictionary<string, object?> Paint(string name = "Mephiston Red", string? brandCode = "21-03", string? barcode = null) => new()
    {
        ["brandId"] = BrandId("citadel"),
        ["name"] = name,
        ["rgbR"] = 154,
        ["rgbG"] = 17,
        ["rgbB"] = 21,
        ["hexCode"] = "#9a1115",
        ["brandCode"] = brandCode,
        ["packages"] = barcode is null ? null : new[] { new { barcode } }
    };

    private async Task<PaintWithPackagesDto> CreateAsync(Dictionary<string, object?> paint)
    {
        using var response = await _client.PostAsJsonAsync("/api/v1/paints", paint, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PaintWithPackagesDto>(Ct))!;
    }

    private async Task<(HttpStatusCode Status, string Body)> SendAsync(HttpMethod method, string path, object body)
    {
        using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        using var response = await _client.SendAsync(request, Ct);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Create_stores_normalized_values_and_computes_lab()
    {
        var paint = await CreateAsync(Paint(name: "  Mephiston Red ", barcode: "036000291452"));

        Assert.Equal(("Citadel", "Mephiston Red", "#9A1115", "0036000291452", false),
            (paint.Brand, paint.Name, paint.HexCode, Assert.Single(paint.Packages).Barcode, paint.IsDiscontinued));
        Assert.Equal(1, Count($"""
            Paints p CROSS APPLY dbo.fn_RGBtoLAB(154, 17, 21) lab
            WHERE p.Id = {paint.Id} AND ABS(p.LabL - lab.L) < 0.01 AND ABS(p.LabA - lab.A) < 0.01 AND ABS(p.LabB - lab.B) < 0.01
            """));
    }

    [Theory]
    [InlineData("name", "", "Name")]
    [InlineData("rgbR", 256, "RgbR")]
    [InlineData("hexCode", "#000000", "HexCode")]
    [InlineData("releasedYear", 1500, "ReleasedYear")]
    [InlineData("category", "123456789012345678901234567890123456789012345678901234567890-----", "Category")] // 65 characters
    [InlineData("brandId", 999999, "BrandId")]
    public async Task Create_rejects_an_invalid_field(string field, object value, string error)
    {
        var paint = Paint();
        paint[field] = value;

        var (status, body) = await SendAsync(HttpMethod.Post, "/api/v1/paints", paint);

        Assert.Equal(HttpStatusCode.BadRequest, status);
        using var problem = JsonDocument.Parse(body);
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty(error, out _), body);
        Assert.Equal(0, Count("Paints"));
    }

    [Fact]
    public async Task A_body_without_a_required_field_is_a_bad_request()
    {
        var paint = Paint();
        paint.Remove("rgbG");

        var (status, _) = await SendAsync(HttpMethod.Post, "/api/v1/paints", paint);

        Assert.Equal(HttpStatusCode.BadRequest, status);
    }

    [Theory]
    [InlineData("Another name", "2103", null)]        // same code once normalized
    [InlineData("Another name", "99-99", "0036000291452")] // same barcode
    [InlineData("Mephiston Red", null, null)]         // no code, same name
    public async Task Create_never_overwrites_an_existing_paint(string name, string? brandCode, string? barcode)
    {
        await CreateAsync(Paint(barcode: "036000291452"));

        var (status, _) = await SendAsync(HttpMethod.Post, "/api/v1/paints", Paint(name, brandCode, barcode));

        Assert.Equal(HttpStatusCode.Conflict, status);
        Assert.Equal(1, Count("Paints WHERE Name = 'Mephiston Red'"));
        Assert.Equal(1, Count("Paints"));
    }

    [Fact]
    public async Task Edit_replaces_every_field_and_can_discontinue_and_restore()
    {
        var created = await CreateAsync(Paint(barcode: "036000291452"));
        var edit = Paint(name: "Renamed", barcode: null);
        edit["isDiscontinued"] = true;

        var (status, body) = await SendAsync(HttpMethod.Put, $"/api/v1/paints/{created.Id}", edit);
        var updated = JsonSerializer.Deserialize<PaintWithPackagesDto>(body, JsonSerializerOptions.Web)!;

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(("Renamed", 0, true), (updated.Name, updated.Packages.Count, updated.IsDiscontinued));

        edit["isDiscontinued"] = false;
        await SendAsync(HttpMethod.Put, $"/api/v1/paints/{created.Id}", edit);
        Assert.Equal(1, Count($"Paints WHERE Id = {created.Id} AND IsDiscontinued = 0"));
    }

    [Fact]
    public async Task A_paint_with_no_color_can_be_created_and_is_never_a_match()
    {
        var varnish = Paint(name: "Gloss Varnish", brandCode: "70.510");
        foreach (var field in new[] { "rgbR", "rgbG", "rgbB", "hexCode" })
            varnish.Remove(field);
        varnish["nameEs"] = "Barniz Brillante";
        var red = await CreateAsync(Paint());

        var created = await CreateAsync(varnish);

        Assert.Equal(("Gloss Varnish", "Barniz Brillante", (string?)null, (short?)null), (created.Name, created.NameEs, created.HexCode, created.RgbR));
        Assert.Equal(1, Count($"Paints WHERE Id = {created.Id} AND LabL IS NULL AND ColorFamily IS NULL"));
        var detail = await _client.GetFromJsonAsync<Colorly.Api.Features.Paints.PaintDetailDto>($"/api/v1/paints/{created.Id}", Ct);
        Assert.Empty(detail!.TopEquivalencies);
        Assert.DoesNotContain(Query("sp_FindEquivalentPaints", new { RgbR = 154, RgbG = 17, RgbB = 21, Take = 10 }), match => (int)match.PaintId == created.Id);
        Assert.Contains(Query("sp_FindEquivalentPaints", new { RgbR = 154, RgbG = 17, RgbB = 21, Take = 10 }), match => (int)match.PaintId == red.Id);
    }

    [Fact]
    public async Task A_color_can_be_given_as_hex_alone()
    {
        var paint = Paint();
        foreach (var field in new[] { "rgbR", "rgbG", "rgbB" })
            paint.Remove(field);
        paint["hexCode"] = "#9a1115";

        var created = await CreateAsync(paint);

        Assert.Equal(((short?)154, (short?)17, (short?)21, "#9A1115"), (created.RgbR, created.RgbG, created.RgbB, created.HexCode));
    }

    [Fact]
    public async Task A_paint_keeps_a_bottle_per_size_and_the_detail_lists_them_smallest_first()
    {
        var primer = Paint(name: "Primer", brandCode: "21-99");
        primer["packages"] = new object[]
        {
            new { volumeMl = 250, packageCode = "74.99", barcode = "036000291452" },
            new { volumeMl = 17.5, barcode = "4006381333931" },
            new { packageCode = "73.99" }
        };

        var created = await CreateAsync(primer);
        var detail = await _client.GetFromJsonAsync<PaintWithPackagesDto>($"/api/v1/paints/{created.Id}", Ct);

        Assert.Equal([null, 17.5m, 250m], detail!.Packages.Select(package => package.VolumeMl));
        Assert.Equal(["0036000291452"], detail.Packages.Where(package => package.VolumeMl == 250).Select(package => package.Barcode));
        Assert.All(detail.Packages, package => Assert.False(package.BarcodeDerived));
        Assert.Equal(3, Count("PaintPackages"));
    }

    [Fact]
    public async Task Re_saving_a_paint_keeps_a_worked_out_barcode_marked_as_worked_out()
    {
        // What the catalog import stores for Vallejo: a barcode computed from the code, nobody read it from a bottle.
        var white = UpsertPaint(BrandId("vallejo"), "White", (255, 255, 255), "70.951", "8429551709514", volumeMl: 17, barcodeDerived: true);
        var edit = new Dictionary<string, object?>
        {
            ["brandId"] = BrandId("vallejo"),
            ["name"] = "White (fixed)",
            ["brandCode"] = "70.951",
            ["hexCode"] = "#FFFFFF",
            ["isDiscontinued"] = false,
            ["packages"] = new object[] { new { volumeMl = 17, barcode = "8429551709514" } }
        };

        var (status, body) = await SendAsync(HttpMethod.Put, $"/api/v1/paints/{white}", edit);

        Assert.Equal(HttpStatusCode.OK, status);
        var bottle = Assert.Single(JsonSerializer.Deserialize<PaintWithPackagesDto>(body, JsonSerializerOptions.Web)!.Packages);
        Assert.Equal(("8429551709514", true), (bottle.Barcode, bottle.BarcodeDerived));
    }

    [Fact]
    public async Task A_changed_barcode_or_confirmBarcodes_marks_the_barcode_as_confirmed()
    {
        var white = UpsertPaint(BrandId("vallejo"), "White", (255, 255, 255), "70.951", "8429551709514", volumeMl: 17, barcodeDerived: true);
        var black = UpsertPaint(BrandId("vallejo"), "Black", (0, 0, 0), "70.950", "8429551709507", volumeMl: 17, barcodeDerived: true);
        Dictionary<string, object?> Edit(string name, string code, string barcode, bool confirm) => new()
        {
            ["brandId"] = BrandId("vallejo"),
            ["name"] = name,
            ["brandCode"] = code,
            ["isDiscontinued"] = false,
            ["confirmBarcodes"] = confirm,
            ["packages"] = new object[] { new { volumeMl = 17, barcode } }
        };

        var (changedStatus, _) = await SendAsync(HttpMethod.Put, $"/api/v1/paints/{white}", Edit("White", "70.951", "036000291452", confirm: false));
        var (confirmedStatus, _) = await SendAsync(HttpMethod.Put, $"/api/v1/paints/{black}", Edit("Black", "70.950", "8429551709507", confirm: true));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK], [changedStatus, confirmedStatus]);
        Assert.Equal(1, Count($"PaintPackages WHERE PaintId = {white} AND Barcode = '0036000291452' AND BarcodeDerived = 0"));
        Assert.Equal(1, Count($"PaintPackages WHERE PaintId = {black} AND Barcode = '8429551709507' AND BarcodeDerived = 0"));
    }

    [Fact]
    public async Task Edit_replaces_the_bottles_and_an_edit_without_any_removes_them()
    {
        var created = await CreateAsync(Paint(barcode: "036000291452"));
        var edit = Paint();
        edit["isDiscontinued"] = false;
        edit["packages"] = new object[] { new { volumeMl = 12, barcode = "4006381333931" } };

        var (_, body) = await SendAsync(HttpMethod.Put, $"/api/v1/paints/{created.Id}", edit);
        var package = Assert.Single(JsonSerializer.Deserialize<PaintWithPackagesDto>(body, JsonSerializerOptions.Web)!.Packages);

        Assert.Equal((12m, "4006381333931"), (package.VolumeMl, package.Barcode));
        Assert.Equal(1, Count("PaintPackages"));

        edit.Remove("packages");
        await SendAsync(HttpMethod.Put, $"/api/v1/paints/{created.Id}", edit);
        Assert.Equal(0, Count("PaintPackages"));
    }

    [Theory]
    [InlineData("[{\"barcode\":\"036000291453\"}]", "Packages[0].Barcode")]                      // bad check digit
    [InlineData("[{\"volumeMl\":0}]", "Packages[0].VolumeMl")]
    [InlineData("[{\"volumeMl\":17.55}]", "Packages[0].VolumeMl")]                               // more than one decimal
    [InlineData("[{\"packageCode\":\"...\"}]", "Packages[0].PackageCode")]
    [InlineData("[{\"volumeMl\":17},{\"volumeMl\":17}]", "Packages")]                            // two bottles of one size
    [InlineData("[{\"barcode\":\"036000291452\"},{\"barcode\":\"0036000291452\"}]", "Packages")] // one barcode twice
    public async Task Create_rejects_an_invalid_bottle(string packages, string error)
    {
        var paint = Paint();
        paint["packages"] = JsonSerializer.Deserialize<JsonElement>(packages);

        var (status, body) = await SendAsync(HttpMethod.Post, "/api/v1/paints", paint);

        Assert.Equal(HttpStatusCode.BadRequest, status);
        using var problem = JsonDocument.Parse(body);
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty(error, out _), body);
        Assert.Equal(0, Count("Paints"));
    }

    [Fact]
    public async Task A_barcode_another_paint_has_on_any_of_its_bottles_is_a_conflict_and_changes_nothing()
    {
        var other = Paint(name: "Other", brandCode: "99-99");
        other["packages"] = new object[] { new { volumeMl = 17, barcode = "036000291452" }, new { volumeMl = 60 } };
        await CreateAsync(other);

        var second = Paint(brandCode: "21-03");
        second["packages"] = new object[] { new { volumeMl = 12, barcode = "4006381333931" }, new { volumeMl = 17, barcode = "0036000291452" } };
        var (status, _) = await SendAsync(HttpMethod.Post, "/api/v1/paints", second);

        Assert.Equal(HttpStatusCode.Conflict, status);
        Assert.Equal((1, 2), (Count("Paints"), Count("PaintPackages")));
    }

    [Fact]
    public async Task Create_stores_the_category_trimmed_and_a_blank_one_as_none()
    {
        var model = Paint(name: "White", brandCode: "70.951");
        model["category"] = "  Model Color ";
        var none = Paint(name: "Black", brandCode: "70.950");
        none["category"] = "   ";

        var created = await CreateAsync(model);

        Assert.Equal("Model Color", created.Category);
        Assert.Null((await CreateAsync(none)).Category);
        Assert.Equal(1, Count("Paints WHERE Category = 'Model Color'"));
    }

    [Fact]
    public async Task Edit_replaces_the_category_and_leaving_it_out_clears_it()
    {
        var withCategory = Paint();
        withCategory["category"] = "Base";
        var created = await CreateAsync(withCategory);
        Assert.Equal("Base", created.Category);

        var edit = Paint();
        edit["isDiscontinued"] = false;
        edit["category"] = "Layer";
        var (_, changed) = await SendAsync(HttpMethod.Put, $"/api/v1/paints/{created.Id}", edit);
        Assert.Equal("Layer", JsonSerializer.Deserialize<PaintDto>(changed, JsonSerializerOptions.Web)!.Category);

        edit.Remove("category");
        var (_, cleared) = await SendAsync(HttpMethod.Put, $"/api/v1/paints/{created.Id}", edit);
        Assert.Null(JsonSerializer.Deserialize<PaintDto>(cleared, JsonSerializerOptions.Web)!.Category);
    }

    [Fact]
    public async Task Without_a_code_the_same_name_is_a_conflict_only_in_the_same_category()
    {
        Dictionary<string, object?> NoCode(string? category)
        {
            var paint = Paint(brandCode: null);
            paint["category"] = category;
            return paint;
        }
        await CreateAsync(NoCode("Base"));

        Assert.Equal(HttpStatusCode.Created, (await SendAsync(HttpMethod.Post, "/api/v1/paints", NoCode("Layer"))).Status);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(HttpMethod.Post, "/api/v1/paints", NoCode("Base"))).Status);
        Assert.Equal(2, Count("Paints WHERE Name = 'Mephiston Red'"));
    }

    [Fact]
    public async Task Edit_requires_isDiscontinued()
    {
        var created = await CreateAsync(Paint());

        var (status, _) = await SendAsync(HttpMethod.Put, $"/api/v1/paints/{created.Id}", Paint());

        Assert.Equal(HttpStatusCode.BadRequest, status);
    }

    [Fact]
    public async Task Edit_reports_a_missing_paint_and_a_clash_with_another_one()
    {
        await CreateAsync(Paint());
        var other = await CreateAsync(Paint(name: "Other", brandCode: "21-04"));
        var edit = Paint();
        edit["isDiscontinued"] = false;

        var missing = await SendAsync(HttpMethod.Put, "/api/v1/paints/999999", edit);
        var clash = await SendAsync(HttpMethod.Put, $"/api/v1/paints/{other.Id}", edit);

        Assert.Equal(HttpStatusCode.NotFound, missing.Status);
        Assert.Equal(HttpStatusCode.Conflict, clash.Status);
        Assert.Equal(1, Count($"Paints WHERE Id = {other.Id} AND Name = 'Other'"));
    }

    [Fact]
    public async Task Paint_writes_need_sign_in()
    {
        await using var production = ApiFactory.Create(_database.AppConnectionString, "Production");
        using var client = production.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/v1/paints", Paint(), Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(0, Count("Paints"));
    }
}

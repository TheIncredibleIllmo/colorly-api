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
        _client = _api.CreateClient();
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
        ["barcode"] = barcode
    };

    private async Task<PaintDto> CreateAsync(Dictionary<string, object?> paint)
    {
        using var response = await _client.PostAsJsonAsync("/api/v1/paints", paint, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PaintDto>(Ct))!;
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
            (paint.Brand, paint.Name, paint.HexCode, paint.Barcode, paint.IsDiscontinued));
        Assert.Equal(1, Count($"""
            Paints p CROSS APPLY dbo.fn_RGBtoLAB(154, 17, 21) lab
            WHERE p.Id = {paint.Id} AND ABS(p.LabL - lab.L) < 0.01 AND ABS(p.LabA - lab.A) < 0.01 AND ABS(p.LabB - lab.B) < 0.01
            """));
    }

    [Theory]
    [InlineData("name", "", "Name")]
    [InlineData("rgbR", 256, "RgbR")]
    [InlineData("hexCode", "#000000", "HexCode")]
    [InlineData("barcode", "036000291453", "Barcode")]
    [InlineData("releasedYear", 1500, "ReleasedYear")]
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
        var updated = JsonSerializer.Deserialize<PaintDto>(body, JsonSerializerOptions.Web)!;

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(("Renamed", (string?)null, true), (updated.Name, updated.Barcode, updated.IsDiscontinued));

        edit["isDiscontinued"] = false;
        await SendAsync(HttpMethod.Put, $"/api/v1/paints/{created.Id}", edit);
        Assert.Equal(1, Count($"Paints WHERE Id = {created.Id} AND IsDiscontinued = 0"));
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
    public async Task Paint_writes_do_not_exist_outside_development()
    {
        await using var production = ApiFactory.Create(_database.AppConnectionString, "Production");
        using var client = production.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/v1/paints", Paint(), Ct);

        // The path exists for reading, so an unmapped write is "method not allowed".
        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
        Assert.Equal(0, Count("Paints"));
    }
}

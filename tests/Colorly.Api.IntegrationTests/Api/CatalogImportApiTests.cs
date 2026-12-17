using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Colorly.Api.Features.Admin;
using Colorly.Api.IntegrationTests.Database;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Colorly.Api.IntegrationTests.Api;

public sealed class CatalogImportApiTests(DatabaseFixture database) : DatabaseTest(database)
{
    private const string Header = "brand,name,brandCode,barcode,rgbR,rgbG,rgbB,finish,releasedYear\n";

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

    private async Task<HttpResponseMessage> UploadAsync(byte[] content, HttpClient? client = null, string? fetchSite = null)
    {
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/paints/imports")
        {
            Content = new MultipartFormDataContent { { file, "file", "paints.csv" } }
        };
        if (fetchSite is not null)
            request.Headers.Add("Sec-Fetch-Site", fetchSite);
        return await (client ?? _client).SendAsync(request, Ct);
    }

    private async Task<CatalogImportDto> ImportAsync(string csv)
    {
        using var response = await UploadAsync(Encoding.UTF8.GetBytes(csv));
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var started = (await response.Content.ReadFromJsonAsync<CatalogImportStarted>(Ct))!;

        for (var attempt = 0; attempt < 300; attempt++)
        {
            var import = (await _client.GetFromJsonAsync<CatalogImportDto>($"/api/v1/admin/paints/imports/{started.ImportId}", Ct))!;
            if (import.Status == "Completed")
                return import;
            await Task.Delay(100, Ct); // the rows are imported in the background
        }
        throw new TimeoutException("The import did not finish.");
    }

    [Fact]
    public async Task A_bad_row_is_reported_and_the_others_are_imported()
    {
        var import = await ImportAsync(Header + string.Join('\n',
            "Citadel,\"Red, deep\",21-03,036000291452,154,17,21,Matte,2019",
            "Nobody,Blue,,,0,0,255,,",
            "citadel,Too bright,,,300,0,0,,",
            "Citadel,Bad number,,,red,0,0,,",
            $"Citadel,{new string('x', 65)},,,1,1,1,,",
            "Citadel,Same barcode,99,0036000291452,1,1,1,,",
            "Vallejo,White,70.951,,255,255,255,,"));

        Assert.Equal((7, 2, 5), (import.TotalRows, import.Succeeded, import.Failed));
        Assert.Equal([3, 4, 5, 6, 7], import.Errors.Select(error => error.RowNumber));
        Assert.Equal("Unknown brand 'Nobody'.", import.Errors[0].Error);
        Assert.Contains("already used", import.Errors[4].Error);
        Assert.Equal(2, Count("Paints"));
        Assert.Equal(1, Count("Paints WHERE Name = 'Red, deep' AND Barcode = '0036000291452' AND HexCode = '#9A1115'"));
        Assert.Equal(1, Count("Paints WHERE Name = 'White' AND ABS(LabL - 100) < 0.01"));
    }

    [Fact]
    public async Task Importing_the_same_file_again_updates_instead_of_duplicating()
    {
        // More rows than one batch.
        var rows = Enumerable.Range(1, StartCatalogImportHandler.BatchSize + 1).Select(i => $"Citadel,Paint {i},C{i},,1,2,3,,");
        var csv = Header + string.Join('\n', rows);

        await ImportAsync(csv);
        var second = await ImportAsync(csv);

        Assert.Equal((101, 101, 0), (second.TotalRows, second.Succeeded, second.Failed));
        Assert.Equal(101, Count("Paints"));
    }

    [Theory]
    [InlineData("", "The file is empty.")]
    [InlineData("brand,name\nCitadel,Red", "Missing columns: brandCode, barcode, rgbR, rgbG, rgbB, finish, releasedYear.")]
    public async Task Rejects_a_file_that_cannot_be_imported(string csv, string reason)
    {
        using var response = await UploadAsync(Encoding.UTF8.GetBytes(csv));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(reason, await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal(0, Count("CatalogImports"));
    }

    [Fact]
    public async Task Rejects_a_file_that_is_not_utf8()
    {
        using var response = await UploadAsync([.. Encoding.UTF8.GetBytes(Header), 0xC3, 0x28]);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Rejects_an_upload_from_another_site()
    {
        using var response = await UploadAsync(Encoding.UTF8.GetBytes(Header), fetchSite: "cross-site");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(0, Count("CatalogImports"));
    }

    [Fact]
    public async Task An_unknown_import_is_not_found()
    {
        using var response = await _client.GetAsync("/api/v1/admin/paints/imports/999999", Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Imports_do_not_exist_outside_development()
    {
        await using var production = ApiFactory.Create(_database.AppConnectionString, "Production");
        using var client = production.CreateClient();

        using var response = await UploadAsync(Encoding.UTF8.GetBytes(Header), client);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}

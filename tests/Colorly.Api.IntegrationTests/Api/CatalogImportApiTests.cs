using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Colorly.Api.Common.Contracts;
using Colorly.Api.Common.Identity;
using Colorly.Api.Features.Explore;
using Colorly.Api.Features.Admin;
using Colorly.Api.IntegrationTests.Database;
using Colorly.Core;
using Colorly.Core.Search;
using Colorly.Functions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;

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
        _api = ApiFactory.Create(_database.AppConnectionString, serviceBus: _database.ServiceBusConnectionString);
        _client = _api.CreateClient().SignInAsAdmin();
        await ReceiveAsync(_ => Task.CompletedTask); // drop anything an earlier test left on the queue
    }

    // The API holds a Service Bus connection, and the emulator allows only so many at once.
    public override async ValueTask DisposeAsync()
    {
        _client?.Dispose();
        if (_api is not null)
            await _api.DisposeAsync();
        await base.DisposeAsync();
    }

    private async Task<int> ReceiveAsync(Func<ServiceBusReceivedMessage, Task> handle)
    {
        await using var bus = new ServiceBusClient(_database.ServiceBusConnectionString);
        await using var receiver = bus.CreateReceiver(CatalogImportQueue.Name);
        var count = 0;
        // The API has sent every message before it answers, so they are already on the queue: a short silence means
        // the queue is empty. Each call ends with one such wait, and every test makes at least one call.
        while (await receiver.ReceiveMessageAsync(TimeSpan.FromMilliseconds(500), Ct) is { } message)
        {
            await handle(message);
            await receiver.CompleteMessageAsync(message, Ct);
            count++;
        }
        return count;
    }

    /// <summary>What the Functions host does: hands each queued message to the real function.</summary>
    private Task<int> RunFunctionAsync(int timesPerMessage = 1) => ReceiveAsync(async message =>
    {
        await using var connection = new SqlConnection(_database.AppConnectionString);
        var function = new ImportCatalogBatchFunction(connection, new NoPaintSearch(), TimeProvider.System, NullLogger<ImportCatalogBatchFunction>.Instance);
        for (var i = 0; i < timesPerMessage; i++)
            await function.Run(message, Ct);
    });

    private Task<CatalogImportDto?> GetImportAsync(int id) =>
        _client.GetFromJsonAsync<CatalogImportDto>($"/api/v1/admin/paints/imports/{id}", Ct);

    private async Task<HttpResponseMessage> UploadAsync(byte[] content, HttpClient? client = null)
    {
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/paints/imports")
        {
            Content = new MultipartFormDataContent { { file, "file", "paints.csv" } }
        };
        return await (client ?? _client).SendAsync(request, Ct);
    }

    private async Task<CatalogImportStarted> StartAsync(string csv)
    {
        using var response = await UploadAsync(Encoding.UTF8.GetBytes(csv));
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CatalogImportStarted>(Ct))!;
    }

    private async Task<CatalogImportDto> ImportAsync(string csv)
    {
        var started = await StartAsync(csv);
        await RunFunctionAsync();
        var import = (await GetImportAsync(started.ImportId))!;
        Assert.Equal("Completed", import.Status);
        return import;
    }

    private async Task<int> CitadelPaintCountAsync() =>
        (await _client.GetFromJsonAsync<ExploreBrandDto[]>("/api/v1/explore/brands", Ct))!.Single(brand => brand.Slug == "citadel").PaintCount;

    [Fact]
    public async Task Explore_shows_the_imported_paints_as_soon_as_the_import_is_seen_finished()
    {
        Assert.Equal(0, await CitadelPaintCountAsync()); // and the answer is now in the server's cache

        await ImportAsync(Header + "Citadel,Abaddon Black,,,0,0,0,Matte,2019");

        // The Functions host cannot clear the API's cache; reading the finished import does.
        Assert.Equal(1, await CitadelPaintCountAsync());
    }

    [Fact]
    public async Task Explore_stops_showing_the_paints_of_a_cancelled_import_at_once()
    {
        var import = await ImportAsync(Header + "Citadel,Abaddon Black,,,0,0,0,Matte,2019");
        Assert.Equal(1, await CitadelPaintCountAsync());

        using var cancelled = await _client.PostAsync($"/api/v1/admin/paints/imports/{import.Id}/cancel", null, Ct);
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);

        Assert.Equal(0, await CitadelPaintCountAsync());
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
        Assert.Equal(1, Count("Paints p JOIN PaintPackages pk ON pk.PaintId = p.Id WHERE p.Name = 'Red, deep' AND pk.Barcode = '0036000291452' AND p.HexCode = '#9A1115'"));
        Assert.Equal(1, Count("Paints WHERE Name = 'White' AND ABS(LabL - 100) < 0.01"));
    }

    [Fact]
    public async Task A_category_column_is_imported_and_a_blank_cell_never_erases_it()
    {
        const string withCategory = "brand,name,brandCode,barcode,rgbR,rgbG,rgbB,finish,releasedYear,category\n";
        var import = await ImportAsync(withCategory + string.Join('\n',
            "Vallejo,White,70.951,,255,255,255,,,Model Color",
            "Vallejo,White,72.001,,250,250,250,,,Game Color",
            "Vallejo,Black,70.950,,0,0,0,,,",
            $"Vallejo,Too long,1,,1,1,1,,,{new string('c', 65)}"));

        Assert.Equal((4, 3, 1), (import.TotalRows, import.Succeeded, import.Failed));
        Assert.Equal(1, Count("Paints WHERE Name = 'White' AND BrandCode = '70.951' AND Category = 'Model Color'"));
        Assert.Equal(1, Count("Paints WHERE Name = 'White' AND BrandCode = '72.001' AND Category = 'Game Color'"));
        Assert.Equal(1, Count("Paints WHERE Name = 'Black' AND Category IS NULL"));

        await ImportAsync(withCategory + "Vallejo,White,70.951,,255,255,255,,,");
        Assert.Equal(1, Count("Paints WHERE BrandCode = '70.951' AND Category = 'Model Color'"));
    }

    [Fact]
    public async Task Volume_and_package_code_columns_add_a_bottle_and_vallejos_formula_fills_a_blank_barcode()
    {
        const string withBottles = "brand,name,brandCode,barcode,rgbR,rgbG,rgbB,finish,releasedYear,volumeMl,packageCode\n";
        var import = await ImportAsync(withBottles + string.Join('\n',
            "Vallejo,Black Primer,70.602,,0,0,0,,,17,",
            "Vallejo,Black Primer,70.602,,0,0,0,,,60,73.602",
            "Vallejo,White,70.951,,255,255,255,,,,",
            "Citadel,Mephiston Red,21-03,036000291452,154,17,21,,,12,",
            "Citadel,Corax White,21-04,,240,240,240,,,,",
            "Vallejo,Bad volume,70.999,,1,1,1,,,lots,"));

        Assert.Equal((6, 5, 1), (import.TotalRows, import.Succeeded, import.Failed));
        Assert.Contains("volumeMl", import.Errors.Single().Error);
        Assert.Equal(4, Count("Paints"));
        Assert.Equal(1, Count("PaintPackages WHERE VolumeMl = 17 AND Barcode = '8429551706025' AND BarcodeDerived = 1"));
        Assert.Equal(1, Count("PaintPackages WHERE VolumeMl = 60 AND PackageCode = '73.602' AND Barcode = '8429551736022' AND BarcodeDerived = 1"));
        Assert.Equal(1, Count("PaintPackages WHERE VolumeMl IS NULL AND Barcode = '8429551709514' AND BarcodeDerived = 1"));
        Assert.Equal(1, Count("PaintPackages WHERE VolumeMl = 12 AND Barcode = '0036000291452' AND BarcodeDerived = 0")); // the file's barcode
        Assert.Equal(0, Count("PaintPackages pk JOIN Paints p ON p.Id = pk.PaintId WHERE p.Name = 'Corax White'")); // no formula for Citadel
    }

    [Fact]
    public async Task Vallejos_chart_columns_import_with_hex_a_spanish_name_and_clear_products_without_color()
    {
        // As the chart extractor writes it: a byte order mark first, hex instead of RGB, no barcode, a blank hex for a varnish.
        var csv = "\uFEFFbrand,category,brandCode,name,nameEs,hex\n" + string.Join('\n',
            "Vallejo,Model Color,70.951,White,Blanco,#ffffff",
            "Vallejo,Game Color,72.001,Dead White,,#9A1115",
            "Vallejo,Auxiliary Products,70.510,Gloss Varnish,Barniz Brillante,");

        var import = await ImportAsync(csv);

        Assert.Equal((3, 3, 0), (import.TotalRows, import.Succeeded, import.Failed));
        Assert.Equal(1, Count("Paints WHERE BrandCode = '70.951' AND NameEs = 'Blanco' AND HexCode = '#FFFFFF' AND RgbR = 255 AND RgbG = 255 AND ABS(LabL - 100) < 0.01 AND ColorFamily = 'White'"));
        Assert.Equal(1, Count("Paints WHERE BrandCode = '72.001' AND NameEs IS NULL AND RgbR = 154 AND RgbG = 17 AND RgbB = 21"));
        Assert.Equal(1, Count("Paints WHERE BrandCode = '70.510' AND NameEs = 'Barniz Brillante' AND HexCode IS NULL AND RgbR IS NULL AND LabL IS NULL AND ColorFamily IS NULL"));
        // Vallejo's formula filled the barcodes the file does not have, and says so.
        Assert.Equal(1, Count("PaintPackages pk JOIN Paints p ON p.Id = pk.PaintId WHERE p.BrandCode = '70.951' AND pk.Barcode = '8429551709514' AND pk.BarcodeDerived = 1"));
        Assert.Equal(1, Count("PaintPackages pk JOIN Paints p ON p.Id = pk.PaintId WHERE p.BrandCode = '70.510' AND pk.Barcode = '8429551705103' AND pk.BarcodeDerived = 1"));

        // A line with no color or no Spanish name leaves a stored one alone.
        await ImportAsync("brand,category,brandCode,name,nameEs,hex\nVallejo,Model Color,70.951,White,,");
        Assert.Equal(1, Count("Paints WHERE BrandCode = '70.951' AND NameEs = 'Blanco' AND HexCode = '#FFFFFF'"));
    }

    [Fact]
    public async Task Monuments_columns_import_and_its_paints_are_found_by_the_code_and_the_barcode_on_the_bottle()
    {
        // As the chart extractor writes it, with a UPC-A where one is known.
        var csv = "\uFEFFbrand,category,brandCode,name,nameEs,hex,finish,volumeMl,barcode\n" + string.Join('\n',
            "Monument,Standard Colors,MPA-001,Bold Titanium White,,#FFFFFF,Matte,22,628504411018",
            "Monument,Standard Colors,MPA-012,Sky Blue,,#289FD9,Matte,22,",
            "Monument,Signature Series,MPA-S02,Payne's Grey,,#303A52,Matte,22,",
            "Monument,Primers,MPAP-002,Black,,#0C0E0D,Matte,120,655368004032",
            "Monument,Basing Textures,MPA-T01,Grey Fine,,,,120,");

        var import = await ImportAsync(csv);

        Assert.Equal((5, 5, 0), (import.TotalRows, import.Succeeded, import.Failed));
        string Bottle(string code) => $"PaintPackages pk JOIN Paints p ON p.Id = pk.PaintId WHERE p.BrandCode = '{code}' AND ";
        Assert.Equal(1, Count(Bottle("MPA-001") + "pk.Barcode = '0628504411018' AND pk.BarcodeDerived = 0 AND pk.VolumeMl = 22"));
        Assert.Equal(1, Count(Bottle("MPA-012") + "pk.Barcode LIKE '062850441112_' AND pk.BarcodeDerived = 1"));
        Assert.Equal(1, Count(Bottle("MPA-S02") + "pk.Barcode IS NULL")); // no rule for the later ranges
        Assert.Equal(1, Count("Paints WHERE BrandCode = 'MPA-T01' AND HexCode IS NULL AND ColorFamily IS NULL AND Finish IS NULL"));

        foreach (var query in new[] { $"brandId={BrandId("monument")}&code=MPA-001", $"brandId={BrandId("monument")}&code=mpa%20001", "barcode=628504411018" })
        {
            var found = await _client.GetFromJsonAsync<List<PaintScanResultDto>>($"/api/v1/paints/lookup?{query}", Ct);
            Assert.Equal("Bold Titanium White", Assert.Single(found!).Name);
        }
    }

    [Fact]
    public async Task AKs_columns_import_with_a_barcode_only_where_the_code_gives_one()
    {
        var csv = "\uFEFFbrand,category,brandCode,name,nameEs,hex,finish,volumeMl,barcode\n" + string.Join('\n',
            "AK,Intense,AK11001,White,Blanco,#FFFFFF,Matte,17,",
            "AK,Auxiliary Products,AK11233,Glaze Medium,Medium para Veladuras,,,17,8435568304666",
            "AK,Color Punch,AK11279,Sun Red,Rojo Sol,#D14E3C,Matte,17,",
            "AK,Air Series,AK11920,MiG-25/MiG-31 Grey,Gris MiG-25/MiG-31,#BEBFBA,Matte,17,");

        var import = await ImportAsync(csv);

        Assert.Equal((4, 4, 0), (import.TotalRows, import.Succeeded, import.Failed));
        string Bottle(string code) => $"PaintPackages pk JOIN Paints p ON p.Id = pk.PaintId WHERE p.BrandCode = '{code}' AND ";
        Assert.Equal(1, Count(Bottle("AK11001") + "pk.Barcode LIKE '843556830234_' AND pk.BarcodeDerived = 1"));
        Assert.Equal(1, Count(Bottle("AK11233") + "pk.Barcode = '8435568304666' AND pk.BarcodeDerived = 0 AND p.HexCode IS NULL"));
        Assert.Equal(1, Count(Bottle("AK11279") + "pk.Barcode IS NULL")); // not a checked block
        Assert.Equal(1, Count(Bottle("AK11920") + "pk.Barcode = '8435568315846' AND pk.BarcodeDerived = 1"));

        foreach (var query in new[] { $"brandId={BrandId("ak")}&code=AK%2011233", "barcode=8435568304666" })
        {
            var found = await _client.GetFromJsonAsync<List<PaintScanResultDto>>($"/api/v1/paints/lookup?{query}", Ct);
            Assert.Equal("Glaze Medium", Assert.Single(found!).Name);
        }
    }

    [Fact]
    public async Task Green_Stuff_World_and_Citadel_import_with_their_barcodes_and_pot_sizes()
    {
        var csv = "\uFEFFbrand,category,brandCode,name,nameEs,hex,finish,volumeMl,barcode\n" + string.Join('\n',
            "Green Stuff World,Acrylic Paints,1778,Nuclear White,,#FFFFFF,Matte,17,",
            "Green Stuff World,Colorshift,1552,Cobalt Blue,,#3273B8,Gloss,17,8436554369515",
            "Green Stuff World,Colorshift,1553,Mystic Gold,,#FFEC1B,Gloss,17,",
            "Citadel,Base,21-27,Rakarth Flesh,,#9C998D,Matte,12,5011921187744",
            "Citadel,Shade,24-14,Nuln Oil,,#14100E,Satin,18,5011921278695",
            "Citadel,Shade,24-14,Nuln Oil,,#14100E,Satin,24,",
            "Citadel,Glaze,,Bloodletter,,#F37355,Satin,,");

        var import = await ImportAsync(csv);

        Assert.Equal((7, 7, 0), (import.TotalRows, import.Succeeded, import.Failed));
        string Bottle(string code) => $"PaintPackages pk JOIN Paints p ON p.Id = pk.PaintId WHERE p.BrandCode = '{code}' AND ";
        Assert.Equal(1, Count(Bottle("1778") + "pk.Barcode = '8436574501377' AND pk.BarcodeDerived = 1"));
        Assert.Equal(1, Count(Bottle("1552") + "pk.Barcode = '8436554369515' AND pk.BarcodeDerived = 0"));
        Assert.Equal(1, Count(Bottle("1553") + "pk.Barcode IS NULL")); // not a checked block
        Assert.Equal(1, Count("Paints WHERE BrandCode = '24-14'"));
        Assert.Equal(1, Count(Bottle("24-14") + "pk.VolumeMl = 18 AND pk.Barcode = '5011921278695'"));
        Assert.Equal(1, Count(Bottle("24-14") + "pk.VolumeMl = 24 AND pk.Barcode IS NULL"));
        Assert.Equal(1, Count("Paints WHERE Name = 'Bloodletter' AND BrandCode IS NULL"));

        foreach (var query in new[] { $"brandId={BrandId("citadel")}&code=2127", "barcode=5011921187744" })
        {
            var found = await _client.GetFromJsonAsync<List<PaintScanResultDto>>($"/api/v1/paints/lookup?{query}", Ct);
            Assert.Equal("Rakarth Flesh", Assert.Single(found!).Name);
        }
    }

    [Fact]
    public async Task Ammo_imports_with_the_barcodes_its_codes_give()
    {
        Admin.Execute("INSERT INTO Brands (Name, Slug) VALUES (N'AMMO by Mig Jimenez', N'ammo-by-mig-jimenez')");

        var import = await ImportAsync("\uFEFFbrand,category,brandCode,name,nameEs,hex,finish,volumeMl,barcode\n" + string.Join('\n',
            "AMMO by Mig Jimenez,ATOM,ATOM-20061,Navy Blue,Azul Marino,#1D2A44,Matte,20,",
            "AMMO by Mig Jimenez,Ionic,IONIC-0100,Medium Green,Verde Medio,#3E7A46,Satin,20,"));

        Assert.Equal((2, 2, 0), (import.TotalRows, import.Succeeded, import.Failed));
        foreach (var (barcode, name) in new[] { ("8432074200611", "Navy Blue"), ("8432074901006", "Medium Green") })
        {
            var found = await _client.GetFromJsonAsync<List<PaintScanResultDto>>($"/api/v1/paints/lookup?barcode={barcode}", Ct);
            Assert.Equal(name, Assert.Single(found!).Name);
        }
    }

    [Fact]
    public async Task A_color_that_is_half_given_or_disagrees_with_itself_fails_only_its_row()
    {
        var import = await ImportAsync("brand,name,hex,rgbR,rgbG,rgbB\n" + string.Join('\n',
            "Vallejo,Half,,255,,",
            "Vallejo,Disagrees,#000000,255,255,255",
            "Vallejo,Bad hex,red,,,",
            "Vallejo,Agrees,#FFFFFF,255,255,255",
            "Vallejo,Only rgb,,10,20,30"));

        Assert.Equal((5, 2, 3), (import.TotalRows, import.Succeeded, import.Failed));
        Assert.Equal([2, 3, 4], import.Errors.Select(error => error.RowNumber));
        Assert.Equal(1, Count("Paints WHERE Name = 'Only rgb' AND HexCode = '#0A141E'"));
    }

    [Fact]
    public async Task A_file_without_the_category_column_still_imports()
    {
        var import = await ImportAsync(Header + "Vallejo,White,70.951,,255,255,255,,");

        Assert.Equal((1, 1, 0), (import.TotalRows, import.Succeeded, import.Failed));
        Assert.Equal(1, Count("Paints WHERE Category IS NULL"));
    }

    [Fact]
    public void A_message_queued_before_categories_existed_still_reads()
    {
        const string old = """{"importId":7,"rows":[{"rowNumber":2,"brand":"Vallejo","name":"White","brandCode":"","barcode":"","rgbR":"1","rgbG":"2","rgbB":"3","finish":"","releasedYear":""}]}""";

        var batch = JsonSerializer.Deserialize<ImportCatalogBatch>(old, JsonSerializerOptions.Web)!;

        Assert.Equal("", batch.Rows[0].Category);
    }

    [Fact]
    public async Task Importing_the_same_file_again_updates_instead_of_duplicating()
    {
        // More rows than one message holds.
        var rows = Enumerable.Range(1, 101).Select(i => $"Citadel,Paint {i},C{i},,1,2,3,,");
        var csv = Header + string.Join('\n', rows);

        await ImportAsync(csv);
        var second = await ImportAsync(csv);

        Assert.Equal((101, 101, 0), (second.TotalRows, second.Succeeded, second.Failed));
        Assert.Equal(101, Count("Paints"));
    }

    [Fact]
    public async Task An_import_is_recorded_under_the_signed_in_admin()
    {
        await StartAsync(Header + "Citadel,Red,1,,1,2,3,,");

        Assert.Equal(1, Count($"CatalogImports WHERE CreatedBy = '{TestSignIn.AdminId}'"));
    }

    [Fact]
    public async Task An_accepted_import_waits_on_the_queue_until_the_function_runs()
    {
        var started = await StartAsync(Header + "Citadel,Red,1,,1,2,3,,");

        var waiting = await GetImportAsync(started.ImportId);
        var delivered = await RunFunctionAsync(timesPerMessage: 2); // a redelivered message must be harmless
        var done = await GetImportAsync(started.ImportId);

        Assert.Equal(("Processing", 0), (waiting!.Status, waiting.Succeeded));
        Assert.Equal(1, delivered);
        Assert.Equal(("Completed", 1, 0), (done!.Status, done.Succeeded, done.Failed));
        Assert.Equal(1, Count("Paints"));
    }

    [Fact]
    public async Task Long_fields_are_cut_and_large_files_are_split_to_fit_messages()
    {
        // 100 rows of long non-ASCII text are about 1 MB as JSON; one message is limited to 256 KB.
        var text = new string('é', 5000);
        var rows = Enumerable.Range(1, 100).Select(i => $"Citadel,{text},C{i},,1,2,3,{text},");

        var started = await StartAsync(Header + string.Join('\n', rows));
        var messages = await RunFunctionAsync();
        var import = (await GetImportAsync(started.ImportId))!;

        Assert.True(messages > 1);
        Assert.Equal(("Completed", 0, 100), (import.Status, import.Succeeded, import.Failed));
    }

    [Theory]
    [InlineData("", "The file is empty.")]
    [InlineData("brand,rgbR\nCitadel,1", "Missing columns: name.")]
    [InlineData("brand,name,brand_code\nCitadel,Red,1", "Unknown columns: brand_code.")] // a misspelled header must not import the file without that data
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
    public async Task An_unknown_import_is_not_found()
    {
        using var response = await _client.GetAsync("/api/v1/admin/paints/imports/999999", Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task The_import_list_has_the_newest_first_with_their_counts_and_no_failed_rows()
    {
        var first = await ImportAsync(Header + "Vallejo,White,70.951,,255,255,255,,\n");
        var second = await ImportAsync(Header + "Nobody,Blue,,,0,0,255,,\nVallejo,Black,70.950,,0,0,0,,\n");

        var list = (await _client.GetFromJsonAsync<List<CatalogImportDto>>("/api/v1/admin/paints/imports", Ct))!;

        Assert.Equal([second.Id, first.Id], list.Select(import => import.Id));
        Assert.Equal(("Completed", 2, 1, 1), (list[0].Status, list[0].TotalRows, list[0].Succeeded, list[0].Failed));
        Assert.Empty(list[0].Errors);
        var one = (await _client.GetFromJsonAsync<List<CatalogImportDto>>("/api/v1/admin/paints/imports?take=1", Ct))!;
        Assert.Equal([second.Id], one.Select(import => import.Id));
    }

    [Fact]
    public async Task Count_says_how_many_imports_the_list_can_page_through()
    {
        Assert.Equal(0, (await _client.GetFromJsonAsync<ImportCountDto>("/api/v1/admin/paints/imports/count", Ct))!.Total);
        await ImportAsync(Header + "Vallejo,White,70.951,,255,255,255,,\n");
        await ImportAsync(Header + "Vallejo,Black,70.950,,0,0,0,,\n");

        Assert.Equal(2, (await _client.GetFromJsonAsync<ImportCountDto>("/api/v1/admin/paints/imports/count", Ct))!.Total);
    }

    [Fact]
    public async Task An_import_says_who_uploaded_it_and_an_erased_uploader_leaves_no_email()
    {
        using var uploader = _api.CreateClient().SignInAs("uploader", AuthPolicies.AdminRole, email: "uploader@example.test");
        using var response = await UploadAsync(Encoding.UTF8.GetBytes(Header + "Vallejo,White,70.951,,255,255,255,,\n"), uploader);
        var started = (await response.Content.ReadFromJsonAsync<CatalogImportStarted>(Ct))!;

        var one = await GetImportAsync(started.ImportId);
        var listed = (await _client.GetFromJsonAsync<List<CatalogImportDto>>("/api/v1/admin/paints/imports", Ct))!;

        Assert.Equal("uploader@example.test", one!.UploadedByEmail);
        Assert.Equal("uploader@example.test", Assert.Single(listed).UploadedByEmail);

        Execute("sp_EraseUser", new { UserId = "uploader" });

        Assert.Null((await GetImportAsync(started.ImportId))!.UploadedByEmail);
        Assert.Null((await _client.GetFromJsonAsync<List<CatalogImportDto>>("/api/v1/admin/paints/imports", Ct))![0].UploadedByEmail);
    }

    [Fact]
    public async Task The_import_list_pages_back_to_older_imports_with_skip()
    {
        var first = await ImportAsync(Header + "Vallejo,White,70.951,,255,255,255,,\n");
        var second = await ImportAsync(Header + "Vallejo,Black,70.950,,0,0,0,,\n");
        var third = await ImportAsync(Header + "Vallejo,Red,70.926,,200,0,0,,\n");

        async Task<int[]> Ids(string query) =>
            [.. (await _client.GetFromJsonAsync<List<CatalogImportDto>>("/api/v1/admin/paints/imports" + query, Ct))!.Select(import => import.Id)];

        Assert.Equal([second.Id], await Ids("?take=1&skip=1"));
        Assert.Equal([first.Id], await Ids("?take=2&skip=2"));
        Assert.Empty(await Ids("?take=5&skip=3"));
        Assert.Equal([third.Id, second.Id, first.Id], await Ids("?take=5"));
    }

    [Fact]
    public async Task A_negative_skip_is_refused()
    {
        using var response = await _client.GetAsync("/api/v1/admin/paints/imports?skip=-1", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(51)]
    public async Task The_import_list_take_is_bounded(int take)
    {
        using var response = await _client.GetAsync($"/api/v1/admin/paints/imports?take={take}", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task The_import_list_is_for_Admins_only()
    {
        using var painter = _api.CreateClient().SignInAs("alice");
        using var production = ApiFactory.Create(_database.AppConnectionString, "Production");
        using var anonymous = production.CreateClient();

        using var forbidden = await painter.GetAsync("/api/v1/admin/paints/imports", Ct);
        using var unauthorized = await anonymous.GetAsync("/api/v1/admin/paints/imports", Ct);

        Assert.Equal([HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized], [forbidden.StatusCode, unauthorized.StatusCode]);
    }

    [Fact]
    public async Task Imports_need_sign_in()
    {
        await using var production = ApiFactory.Create(_database.AppConnectionString, "Production");
        using var client = production.CreateClient();

        using var response = await UploadAsync(Encoding.UTF8.GetBytes(Header), client);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private Task<HttpResponseMessage> CancelAsync(int id) =>
        _client.PostAsync($"/api/v1/admin/paints/imports/{id}/cancel", null, Ct);

    [Fact]
    public async Task Cancelling_a_finished_import_undoes_it_and_the_status_says_so()
    {
        var started = await StartAsync(Header + "Vallejo,White,70.951,,255,255,255,,\nVallejo,Black,70.950,,0,0,0,,\nNobody,Blue,,,0,0,255,,");
        await RunFunctionAsync();
        Assert.Equal(2, Count("Paints"));

        using var response = await CancelAsync(started.ImportId);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cancelled = (await response.Content.ReadFromJsonAsync<CatalogImportCancelled>(Ct))!;
        Assert.Equal((started.ImportId, 2, false), (cancelled.ImportId, cancelled.RolledBackRows, cancelled.AlreadyCancelled));
        Assert.Equal(0, Count("Paints"));

        var import = (await GetImportAsync(started.ImportId))!;
        Assert.Equal("Cancelled", import.Status);
        Assert.Equal((3, 0, 1, 2), (import.TotalRows, import.Succeeded, import.Failed, import.CancelledRows));
        Assert.Equal([4], import.Errors.Select(error => error.RowNumber)); // only the real failure is listed
    }

    [Fact]
    public async Task Batches_still_on_the_queue_when_the_import_is_cancelled_import_nothing()
    {
        var started = await StartAsync(Header + "Vallejo,White,70.951,,255,255,255,,\nVallejo,Black,70.950,,0,0,0,,");

        using var response = await CancelAsync(started.ImportId);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Cancelling", (await GetImportAsync(started.ImportId))!.Status); // no row has reported yet

        await RunFunctionAsync();

        Assert.Equal(0, Count("Paints"));
        var import = (await GetImportAsync(started.ImportId))!;
        Assert.Equal(("Cancelled", 0, 0, 2), (import.Status, import.Succeeded, import.Failed, import.CancelledRows));
    }

    [Fact]
    public async Task Cancelling_twice_answers_ok_and_an_unknown_or_invalid_id_is_rejected()
    {
        var started = await StartAsync(Header + "Vallejo,White,70.951,,255,255,255,,");
        await RunFunctionAsync();
        (await CancelAsync(started.ImportId)).Dispose();

        using var again = await CancelAsync(started.ImportId);
        var second = (await again.Content.ReadFromJsonAsync<CatalogImportCancelled>(Ct))!;
        Assert.True(second.AlreadyCancelled);
        Assert.Equal(1, second.RolledBackRows);

        using var unknown = await CancelAsync(99999);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        using var invalid = await CancelAsync(0);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }
}

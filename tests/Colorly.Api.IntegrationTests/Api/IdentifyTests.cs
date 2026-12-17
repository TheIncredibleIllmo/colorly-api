using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Colorly.Api.Common.Contracts;
using Colorly.Api.Common.Ocr;
using Colorly.Api.Features.Paints;
using Colorly.Api.IntegrationTests.Database;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Colorly.Api.IntegrationTests.Api;

public sealed class IdentifyTests(DatabaseFixture database) : DatabaseTest(database)
{
    private const string Route = "/api/v1/paints/identify";

    private readonly DatabaseFixture _database = database;
    private readonly List<IDisposable> _disposables = [];
    private int _white, _citadelWhite;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _white = UpsertPaint(BrandId("vallejo"), "White", (255, 255, 255), code: "70.951");
        UpsertPaint(BrandId("vallejo"), "Black", (0, 0, 0), code: "70.950");
        _citadelWhite = UpsertPaint(BrandId("citadel"), "Corax White", (240, 240, 240), code: "70-951");
    }

    public override ValueTask DisposeAsync()
    {
        foreach (var disposable in _disposables) disposable.Dispose();
        return base.DisposeAsync();
    }

    private HttpClient Client(FakeTextReader? reader, string user = "alice")
    {
        var api = ApiFactory.Create(_database.AppConnectionString, "Production",
            configureServices: reader is null ? null : services => services.AddSingleton<ITextReader>(reader)); // the last registration wins
        _disposables.Add(api);
        return api.CreateClient().SignInAs(user);
    }

    private static MultipartFormDataContent Photo(byte[] bytes, string field = "image")
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        return new MultipartFormDataContent { { file, field, "code.jpg" } };
    }

    private static async Task<PaintIdentifyResponse> ReadAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PaintIdentifyResponse>(Ct))!;
    }

    [Fact]
    public async Task A_photo_of_a_code_finds_the_paints_with_that_code()
    {
        var reader = new FakeTextReader("VALLEJO", "70 951", "17 ML");
        var client = Client(reader);

        var result = await ReadAsync(await client.PostAsync(Route, Photo(TestImages.Jpeg(800, 600)), Ct));

        Assert.Equal(["VALLEJO", "70 951", "17 ML"], result.RecognizedText);
        Assert.Equal([_white, _citadelWhite], result.Candidates.Select(p => p.Id).Order());
        Assert.Equal(1, reader.Calls);
    }

    [Fact]
    public async Task Candidates_carry_the_category()
    {
        var model = UpsertPaint(BrandId("vallejo"), "Black", (0, 0, 0), code: "70.950", category: "Model Color");

        var result = await ReadAsync(await Client(new FakeTextReader("70.950")).PostAsync(Route, Photo(TestImages.Jpeg(800, 600)), Ct));

        var candidate = Assert.Single(result.Candidates);
        Assert.Equal((model, "Model Color"), (candidate.Id, candidate.Category));
    }

    [Fact]
    public async Task A_brand_named_in_the_text_ranks_its_paints_first()
    {
        var vallejo = await ReadAsync(await Client(new FakeTextReader("Vallejo", "70.951")).PostAsync(Route, Photo(TestImages.Jpeg(800, 600)), Ct));
        var citadel = await ReadAsync(await Client(new FakeTextReader("CITADEL colour", "70.951")).PostAsync(Route, Photo(TestImages.Jpeg(800, 600)), Ct));

        Assert.Equal([_white, _citadelWhite], vallejo.Candidates.Select(p => p.Id));
        Assert.Equal([_citadelWhite, _white], citadel.Candidates.Select(p => p.Id));
    }

    [Fact]
    public async Task Text_that_is_not_a_code_returns_what_was_read_and_no_candidates()
    {
        var result = await ReadAsync(await Client(new FakeTextReader("Lot 4417", "17 ML", "Keep away from children"))
            .PostAsync(Route, Photo(TestImages.Png(800, 600)), Ct));

        Assert.Equal(3, result.RecognizedText.Count);
        Assert.Empty(result.Candidates);
    }

    [Fact]
    public async Task A_photo_with_no_text_is_an_empty_answer_not_an_error()
    {
        var result = await ReadAsync(await Client(new FakeTextReader()).PostAsync(Route, Photo(TestImages.Jpeg(800, 600)), Ct));

        Assert.Empty(result.RecognizedText);
        Assert.Empty(result.Candidates);
    }

    [Fact]
    public async Task Each_candidate_says_whether_the_caller_owns_it()
    {
        var alice = Client(new FakeTextReader("70.951"), "alice");
        await alice.PutAsync($"/api/v1/users/me/inventory/{_white}", null, Ct);

        var mine = await ReadAsync(await alice.PostAsync(Route, Photo(TestImages.Jpeg(800, 600)), Ct));
        var bobs = await ReadAsync(await Client(new FakeTextReader("70.951"), "bob").PostAsync(Route, Photo(TestImages.Jpeg(800, 600)), Ct));

        Assert.True(mine.Candidates.Single(p => p.Id == _white).IsInInventory);
        Assert.All(bobs.Candidates, p => Assert.False(p.IsInInventory));
    }

    [Fact]
    public async Task Without_a_text_reader_configured_the_route_is_503()
    {
        using var response = await Client(reader: null).PostAsync(Route, Photo(TestImages.Jpeg(800, 600)), Ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task A_reader_that_fails_is_503_and_not_a_server_error()
    {
        using var response = await Client(new FakeTextReader { Fails = true }).PostAsync(Route, Photo(TestImages.Jpeg(800, 600)), Ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task A_bad_photo_is_400_and_never_reaches_the_reader()
    {
        var reader = new FakeTextReader("70.951");
        var client = Client(reader);

        var notAnImage = new byte[2000];
        var tooBig = TestImages.Jpeg(800, 600, padTo: IdentifyPaintCommand.MaxBytes + 1);
        var tooSmall = TestImages.Png(40, 40);
        var tooLarge = TestImages.Png(20_000, 600);

        foreach (var body in new[] { notAnImage, tooBig, tooSmall, tooLarge, Array.Empty<byte>() })
        {
            using var response = await client.PostAsync(Route, Photo(body), Ct);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
        Assert.Equal(0, reader.Calls);
    }

    [Fact]
    public async Task The_largest_allowed_photo_is_accepted()
    {
        var client = Client(new FakeTextReader("70.951"));

        using var response = await client.PostAsync(Route, Photo(TestImages.Jpeg(800, 600, padTo: IdentifyPaintCommand.MaxBytes)), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task A_request_without_the_image_field_is_400()
    {
        using var wrongField = await Client(new FakeTextReader()).PostAsync(Route, Photo(TestImages.Jpeg(800, 600), field: "photo"), Ct);
        using var noBody = await Client(new FakeTextReader()).PostAsync(Route, new StringContent("{}"), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, wrongField.StatusCode);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, noBody.StatusCode);
    }

    [Fact]
    public async Task Needs_sign_in()
    {
        var api = ApiFactory.Create(_database.AppConnectionString, "Production");
        _disposables.Add(api);

        using var response = await api.CreateClient().PostAsync(Route, Photo(TestImages.Jpeg(800, 600)), Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task The_eleventh_photo_in_a_minute_is_429_for_that_user_only()
    {
        var reader = new FakeTextReader("70.951");
        var alice = Client(reader, "alice");
        var photo = TestImages.Jpeg(800, 600);

        for (var i = 0; i < 10; i++)
        {
            using var ok = await alice.PostAsync(Route, Photo(photo), Ct);
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        }
        using var limited = await alice.PostAsync(Route, Photo(photo), Ct);
        using var other = await Client(reader, "bob").PostAsync(Route, Photo(photo), Ct);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
        Assert.Equal(11, reader.Calls); // the rejected one was never read
    }
}

using System.Net;
using Colorly.Api.Features.Media;
using Colorly.Api.IntegrationTests.Database;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Colorly.Api.IntegrationTests.Api;

internal sealed class FakeMediaReader : IMediaReader
{
    public Dictionary<string, byte[]> Files { get; } = [];

    public Task<MediaFile?> OpenAsync(string container, string blob, CancellationToken ct) =>
        Task.FromResult(Files.TryGetValue($"{container}/{blob}", out var bytes) ? new MediaFile(new MemoryStream(bytes), "image/webp") : null);
}

public sealed class MediaTests(DatabaseFixture database) : DatabaseTest(database)
{
    private readonly DatabaseFixture _database = database;
    private readonly FakeMediaReader _media = new();
    private WebApplicationFactory<Program> _api = null!;
    private HttpClient _client = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _api = ApiFactory.Create(_database.AppConnectionString, "Production",
            configureServices: services => services.Replace(ServiceDescriptor.Singleton<IMediaReader>(_media)));
        _client = _api.CreateClient(); // nobody is signed in
    }

    public override async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _api.DisposeAsync();
        await base.DisposeAsync();
    }

    [Fact]
    public async Task A_logo_is_read_without_signing_in_and_kept_by_the_browser()
    {
        _media.Files["brand-logos/1/a.webp"] = [1, 2, 3];

        var response = await _client.GetAsync("/api/v1/media/brand-logos/1/a.webp", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/webp", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal([1, 2, 3], await response.Content.ReadAsByteArrayAsync(Ct));
        Assert.Contains("immutable", response.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task A_profile_photo_is_read_too()
    {
        _media.Files["avatars/u1/x-sm.webp"] = [9];

        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/api/v1/media/avatars/u1/x-sm.webp", Ct)).StatusCode);
    }

    [Fact]
    public async Task A_picture_that_is_not_there_answers_404() =>
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/api/v1/media/brand-logos/1/none.webp", Ct)).StatusCode);

    [Fact]
    public async Task Another_container_answers_404_even_when_the_file_exists()
    {
        _media.Files["imports/1/file.csv"] = [1];

        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/api/v1/media/imports/1/file.csv", Ct)).StatusCode);
    }
}

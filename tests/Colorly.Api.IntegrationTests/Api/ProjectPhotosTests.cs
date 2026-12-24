using System.Net;
using System.Net.Http.Json;
using Colorly.Api.Common.Limits;
using Colorly.Api.Common.ProjectPhotos;
using Colorly.Api.Features.Projects;
using Colorly.Api.IntegrationTests.Database;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SkiaSharp;

namespace Colorly.Api.IntegrationTests.Api;

/// <summary>Photos of a project and the colors picked on them: private to the owner, and gone with the project or the account.</summary>
public sealed class ProjectPhotosTests(DatabaseFixture database) : DatabaseTest(database)
{
    private const string Route = "/api/v1/projects";

    private readonly DatabaseFixture _database = database;
    private readonly FakeProjectPhotoStore _photos = new();
    private WebApplicationFactory<Program> _api = null!;
    private HttpClient _alice = null!;
    private HttpClient _bob = null!;
    private int _red, _project;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _api = ApiFactory.Create(_database.AppConnectionString, "Production", configureServices: services =>
        {
            services.Use(new FakeAvatarStore(), new FakeIdentityAdmin());
            services.Replace(ServiceDescriptor.Singleton<IProjectPhotoStore>(_photos));
        });
        _alice = _api.CreateClient().SignInAs("alice");
        _bob = _api.CreateClient().SignInAs("bob");
        _red = UpsertPaint(BrandId("citadel"), "Red", (200, 20, 20));

        using var created = await _alice.PostAsJsonAsync(Route, new { name = "Marines", steps = Array.Empty<object>() }, Ct);
        _project = (await created.Content.ReadFromJsonAsync<ProjectDto>(Ct))!.Id;
    }

    public override async ValueTask DisposeAsync()
    {
        _alice.Dispose();
        _bob.Dispose();
        await _api.DisposeAsync();
        await base.DisposeAsync();
    }

    private static byte[] Picture(int width = 2000, int height = 1000)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.SteelBlue);
        using var image = SKImage.FromBitmap(bitmap);
        return image.Encode(SKEncodedImageFormat.Png, 90).ToArray();
    }

    private async Task<HttpResponseMessage> UploadAsync(HttpClient client, byte[]? bytes = null, int? project = null)
    {
        using var form = new MultipartFormDataContent { { new ByteArrayContent(bytes ?? Picture()), "file", "model.png" } };
        return await client.PostAsync($"{Route}/{project ?? _project}/photos", form, Ct);
    }

    private async Task<int> AddAsync()
    {
        using var response = await UploadAsync(_alice);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ProjectDto>(Ct))!.Photos[^1].Id;
    }

    private Task<ProjectDto?> ReadAsync() => _alice.GetFromJsonAsync<ProjectDto>($"{Route}/{_project}", Ct);

    private string Path(int photo, string rest = "") => $"{Route}/{_project}/photos/{photo}{rest}";

    [Fact]
    public async Task A_photo_is_added_shown_on_the_project_and_read_in_both_sizes()
    {
        var first = await AddAsync();
        var second = await AddAsync();

        var project = (await ReadAsync())!;
        var list = (await _alice.GetFromJsonAsync<PaginatedProjects>(Route, Ct))!;
        Assert.Equal([(first, 1600, 800), (second, 1600, 800)], project.Photos.Select(photo => (photo.Id, photo.Width, photo.Height)));
        Assert.Equal(DateTimeKind.Utc, project.Photos[0].CreatedAt.Kind);
        Assert.Equal(first, Assert.Single(list.Items).CoverPhotoId);

        foreach (var (size, width) in new[] { ("sm", 480), ("lg", 1600) })
        {
            using var picture = await _alice.GetAsync(Path(first, $"/{size}"), Ct);
            Assert.Equal("image/webp", picture.Content.Headers.ContentType?.MediaType);
            Assert.Equal((true, true), (picture.Headers.CacheControl?.NoStore, picture.Headers.CacheControl?.Private));
            using var bitmap = SKBitmap.Decode(await picture.Content.ReadAsByteArrayAsync(Ct));
            Assert.Equal(width, bitmap.Width);
        }
    }

    [Fact]
    public async Task Someone_elses_photo_cannot_be_read_changed_or_deleted()
    {
        var photo = await AddAsync();
        using var visitor = _api.CreateClient();

        using var upload = await UploadAsync(_bob);
        using var read = await _bob.GetAsync(Path(photo, "/lg"), Ct);
        using var colors = await _bob.PutAsJsonAsync(Path(photo, "/colors"), new { colors = Array.Empty<object>() }, Ct);
        using var delete = await _bob.DeleteAsync(Path(photo), Ct);
        using var signedOut = await visitor.GetAsync(Path(photo, "/lg"), Ct);

        Assert.All([upload, read, colors, delete], response => Assert.Equal(HttpStatusCode.NotFound, response.StatusCode));
        Assert.Equal(HttpStatusCode.Unauthorized, signedOut.StatusCode);
        Assert.Single(_photos.Photos); // bob's refused upload was not kept
        Assert.Single((await ReadAsync())!.Photos);
    }

    [Fact]
    public async Task Picked_colors_are_replaced_as_a_whole_and_keep_their_paint()
    {
        var photo = await AddAsync();

        async Task<HttpStatusCode> SaveAsync(params object[] colors)
        {
            using var response = await _alice.PutAsJsonAsync(Path(photo, "/colors"), new { colors }, Ct);
            return response.StatusCode;
        }

        Assert.Equal(HttpStatusCode.OK, await SaveAsync(new { x = 0.1, y = 0.2, hexCode = "#112233" }));
        Assert.Equal(HttpStatusCode.OK, await SaveAsync(
            new { x = 0.25, y = 0.75, hexCode = "#c81414", paintId = _red }, new { x = 1, y = 0, hexCode = "#FFFFFF" }));

        var saved = Assert.Single((await ReadAsync())!.Photos).Colors;
        Assert.Equal([(0.25m, 0.75m, "#C81414"), (1m, 0m, "#FFFFFF")], saved.Select(color => (color.X, color.Y, color.HexCode)));
        Assert.Equal((_red, "Red", "Citadel", "#C81414"), (saved[0].Paint!.PaintId, saved[0].Paint!.Name, saved[0].Paint!.Brand, saved[0].Paint!.HexCode));
        Assert.Null(saved[1].Paint);

        Assert.Equal(HttpStatusCode.BadRequest, await SaveAsync(new { x = 0, y = 0, hexCode = "#000000", paintId = 999999 }));

        // A paint that left the catalog keeps its place, without its name, and does not block the next change.
        Execute("sp_DeletePaints", new { PaintIdsJson = $"[{_red}]" });
        Assert.Equal(HttpStatusCode.OK, await SaveAsync(new { x = 0.5, y = 0.5, hexCode = "#C81414", paintId = _red }));
        var left = Assert.Single(Assert.Single((await ReadAsync())!.Photos).Colors);
        Assert.Equal((_red, null), (left.Paint!.PaintId, left.Paint.Name));
    }

    [Fact]
    public async Task A_deleted_photo_or_project_takes_its_pictures_with_it()
    {
        var first = await AddAsync();
        await AddAsync();

        using var deletePhoto = await _alice.DeleteAsync(Path(first), Ct);
        Assert.Equal(HttpStatusCode.NoContent, deletePhoto.StatusCode);
        Assert.Single(_photos.Photos);
        Assert.Single((await ReadAsync())!.Photos);
        using var again = await _alice.DeleteAsync(Path(first), Ct);
        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);

        using var deleteProject = await _alice.DeleteAsync($"{Route}/{_project}", Ct);
        Assert.Equal(HttpStatusCode.NoContent, deleteProject.StatusCode);
        Assert.Empty(_photos.Photos);
        Assert.Equal(0, Count("ProjectPhotos"));
    }

    [Fact]
    public async Task Erasing_the_account_deletes_every_photo()
    {
        var photo = await AddAsync();
        using (await _alice.PutAsJsonAsync(Path(photo, "/colors"), new { colors = new[] { new { x = 0, y = 0, hexCode = "#000000" } } }, Ct)) { }

        using var response = await _alice.DeleteAsync("/api/v1/users/me", Ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(_photos.Photos);
        Assert.Equal(0, Count("ProjectPhotos") + Count("ProjectPhotoColors"));
    }

    [Fact]
    public async Task A_project_keeps_a_few_photos_and_refuses_what_is_not_a_photo()
    {
        for (var i = 0; i < PersonalLimits.ProjectPhotos; i++)
            await AddAsync();

        using var full = await UploadAsync(_alice);
        using var notAnImage = await UploadAsync(_alice, new byte[3000]);
        using var tiny = await UploadAsync(_alice, [.. Picture(30, 30), .. new byte[2000]]);

        Assert.Equal([HttpStatusCode.Conflict, HttpStatusCode.BadRequest, HttpStatusCode.BadRequest],
            [full.StatusCode, notAnImage.StatusCode, tiny.StatusCode]);
        Assert.Equal(PersonalLimits.ProjectPhotos, _photos.Photos.Count);
    }

    [Fact]
    public async Task Without_a_storage_account_adding_a_photo_says_it_is_unavailable()
    {
        await using var api = ApiFactory.Create(_database.AppConnectionString, "Production"); // the real, unconfigured store
        using var client = api.CreateClient().SignInAs("alice");

        using var response = await UploadAsync(client);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }
}

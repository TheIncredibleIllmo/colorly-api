using System.Net;
using System.Net.Http.Json;
using Colorlyb.Api.Features.Users;
using Colorlyb.Api.IntegrationTests.Database;
using Microsoft.AspNetCore.Mvc.Testing;
using SkiaSharp;

namespace Colorlyb.Api.IntegrationTests.Api;

public sealed class UserAccountTests(DatabaseFixture database) : DatabaseTest(database)
{
    private readonly DatabaseFixture _database = database;
    private readonly FakeAvatarStore _avatars = new();
    private readonly FakeIdentityAdmin _identity = new();
    private WebApplicationFactory<Program> _api = null!;
    private HttpClient _alice = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _api = ApiFactory.Create(_database.AppConnectionString, "Production", configureServices: services => services.Use(_avatars, _identity));
        _alice = _api.CreateClient().SignInAs("alice");
    }

    public override async ValueTask DisposeAsync()
    {
        _alice.Dispose();
        await _api.DisposeAsync();
        await base.DisposeAsync();
    }

    private static byte[] Photo(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.SteelBlue);
        using var image = SKImage.FromBitmap(bitmap);
        return image.Encode(SKEncodedImageFormat.Png, 90).ToArray();
    }

    private Task<HttpResponseMessage> UploadAsync(HttpClient client, byte[] bytes, string fileName = "me.png")
    {
        var form = new MultipartFormDataContent { { new ByteArrayContent(bytes), "file", fileName } };
        return client.PostAsync("/api/v1/users/me/avatar", form, Ct);
    }

    [Fact]
    public async Task A_photo_is_saved_and_its_two_addresses_are_returned()
    {
        using var response = await UploadAsync(_alice, Photo(400, 300));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var urls = await response.Content.ReadFromJsonAsync<AvatarUrlsDto>(Ct);
        var path = Admin.ExecuteScalar<string>("SELECT AvatarPath FROM Users WHERE Id = 'alice'")!;
        Assert.Equal($"https://photos.test/{path}-sm.webp", urls!.AvatarUrlSmall);
        Assert.Equal($"https://photos.test/{path}-md.webp", urls.AvatarUrlMedium);
        Assert.Equal([path], _avatars.Photos["alice"]);
    }

    [Fact]
    public async Task A_new_photo_replaces_the_old_one()
    {
        await UploadAsync(_alice, Photo(400, 400));
        var first = Admin.ExecuteScalar<string>("SELECT AvatarPath FROM Users WHERE Id = 'alice'")!;

        await UploadAsync(_alice, Photo(400, 400));
        var second = Admin.ExecuteScalar<string>("SELECT AvatarPath FROM Users WHERE Id = 'alice'")!;

        Assert.NotEqual(first, second);
        Assert.Equal([second], _avatars.Photos["alice"]);
        Assert.Equal([first], _avatars.Deleted);
    }

    [Fact]
    public async Task A_photo_that_is_too_small_is_refused_and_nothing_is_stored()
    {
        using var response = await UploadAsync(_alice, Photo(150, 150));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(_avatars.Photos);
        Assert.Null(Admin.ExecuteScalar<string?>("SELECT AvatarPath FROM Users WHERE Id = 'alice'"));
    }

    [Fact]
    public async Task A_file_that_is_not_an_allowed_image_is_refused_whatever_its_name_says()
    {
        var gif = new byte[3000];
        "GIF89a"u8.CopyTo(gif);

        using var response = await UploadAsync(_alice, gif, "me.png");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_photo_over_5_MB_is_refused()
    {
        using var response = await UploadAsync(_alice, new byte[5 * 1024 * 1024 + 1]);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Without_a_file_the_request_is_refused()
    {
        using var response = await _alice.PostAsync("/api/v1/users/me/avatar", new MultipartFormDataContent { { new StringContent("x"), "other" } }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Only_a_signed_in_user_can_upload()
    {
        using var anonymous = _api.CreateClient();

        using var response = await UploadAsync(anonymous, Photo(300, 300));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Without_a_storage_account_uploading_says_it_is_unavailable()
    {
        await using var api = ApiFactory.Create(_database.AppConnectionString, "Production"); // the real, unconfigured store
        using var client = api.CreateClient().SignInAs("alice");

        using var response = await UploadAsync(client, Photo(300, 300));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task Erasing_an_account_anonymizes_the_user_and_removes_their_data_everywhere()
    {
        var paint = UpsertPaint(BrandId("citadel"), "Red", (154, 17, 21));
        await UploadAsync(_alice, Photo(300, 300));
        using (await _alice.PutAsync($"/api/v1/users/me/favorite-paints/{paint}", null, Ct)) { }
        using (await _alice.PutAsync($"/api/v1/users/me/inventory/{paint}", null, Ct)) { }
        using (await _alice.PostAsJsonAsync("/api/v1/recipes", new
        {
            name = "Rust",
            ingredients = new[] { new { paintId = paint, ratio = 1m, order = 0 } }
        }, Ct)) { }

        using var response = await _alice.DeleteAsync("/api/v1/users/me", Ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var user = Admin.QuerySingle("SELECT Username, Email, AvatarPath, IsDeleted FROM Users WHERE Id = 'alice'");
        Assert.Equal("Deleted User", (string)user.Username);
        Assert.Equal("erased-alice@deleted.local", (string)user.Email);
        Assert.Null((string?)user.AvatarPath);
        Assert.True((bool)user.IsDeleted);
        Assert.Equal(0, Count("UserFavorites WHERE UserId = 'alice'"));
        Assert.Equal(0, Count("UserPaintInventory WHERE UserId = 'alice'"));
        Assert.Equal(0, Count("PaintRecipes WHERE UserId = 'alice' AND IsDeleted = 0"));
        Assert.Empty(_avatars.Photos["alice"]);
        Assert.Equal(["alice"], _identity.DeletedAccounts);
    }

    [Fact]
    public async Task An_erased_account_cannot_be_used_again()
    {
        using var erase = await _alice.DeleteAsync("/api/v1/users/me", Ct);

        using var response = await _alice.GetAsync("/api/v1/users/me/favorite-paints", Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Erasing_still_erases_the_app_data_when_Entra_cannot_be_reached_or_is_not_set_up()
    {
        _identity.Fail = true;
        using var unreachable = await _alice.DeleteAsync("/api/v1/users/me", Ct);

        Assert.Equal(HttpStatusCode.NoContent, unreachable.StatusCode);
        Assert.True(Admin.ExecuteScalar<bool>("SELECT IsDeleted FROM Users WHERE Id = 'alice'"));

        _identity.Fail = false;
        _identity.IsConfigured = false;
        using var bob = _api.CreateClient().SignInAs("bob");
        using var notConfigured = await bob.DeleteAsync("/api/v1/users/me", Ct);

        Assert.Equal(HttpStatusCode.NoContent, notConfigured.StatusCode);
        Assert.Empty(_identity.DeletedAccounts);
        Assert.True(Admin.ExecuteScalar<bool>("SELECT IsDeleted FROM Users WHERE Id = 'bob'"));
    }

    [Fact]
    public async Task One_user_cannot_erase_another()
    {
        AddUser("bob", "bob@example.com", "Bob");

        using var response = await _alice.DeleteAsync("/api/v1/users/me", Ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.False(Admin.ExecuteScalar<bool>("SELECT IsDeleted FROM Users WHERE Id = 'bob'"));
        Assert.Equal("Bob", Admin.ExecuteScalar<string>("SELECT Username FROM Users WHERE Id = 'bob'"));
    }

    [Fact]
    public async Task Only_a_signed_in_user_can_erase_an_account()
    {
        using var anonymous = _api.CreateClient();

        using var response = await anonymous.DeleteAsync("/api/v1/users/me", Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public void A_user_row_reads_into_the_Admin_shape()
    {
        AddUser("carol", "carol@example.com", "Carol");

        var row = Query("sp_GetUserById", new { UserId = "carol" }).Single();

        Assert.Equal("Carol", (string)row.Username);
        Assert.Empty(Query("sp_GetUserById", new { UserId = "nobody" }));
    }

    private record Me(string Id, string Username, string PreferredLocale, string? AvatarUrlSmall, string? AvatarUrlMedium);

    [Fact]
    public async Task You_can_read_your_profile_and_save_your_language()
    {
        using var upload = await UploadAsync(_alice, Photo(400, 300));
        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);

        var before = (await _alice.GetFromJsonAsync<Me>("/api/v1/users/me", Ct))!;
        using var change = await _alice.PatchAsJsonAsync("/api/v1/users/me/locale", new { locale = "es" }, Ct);
        var after = (await _alice.GetFromJsonAsync<Me>("/api/v1/users/me", Ct))!;

        Assert.Equal(("alice", "en"), (before.Id, before.PreferredLocale));
        Assert.NotNull(before.AvatarUrlMedium);
        Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);
        Assert.Equal("es", after.PreferredLocale);
        Assert.Equal("es", Admin.ExecuteScalar<string>("SELECT PreferredLocale FROM Users WHERE Id = 'alice'"));
    }

    [Theory]
    [InlineData("fr")]
    [InlineData("")]
    public async Task A_language_other_than_english_or_spanish_is_400(string locale)
    {
        using var response = await _alice.PatchAsJsonAsync("/api/v1/users/me/locale", new { locale }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Profile_and_language_need_sign_in()
    {
        using var anonymous = _api.CreateClient();

        using var read = await anonymous.GetAsync("/api/v1/users/me", Ct);
        using var change = await anonymous.PatchAsJsonAsync("/api/v1/users/me/locale", new { locale = "es" }, Ct);

        Assert.Equal([HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized], [read.StatusCode, change.StatusCode]);
    }
}

using System.Net;
using System.Net.Http.Json;
using Colorlyb.Api.Features.Brands;
using Colorlyb.Api.IntegrationTests.Database;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SkiaSharp;

namespace Colorlyb.Api.IntegrationTests.Api;

/// <summary>Logos kept in memory: what a test asserts is what was stored and deleted, not Azure Blob Storage.</summary>
internal sealed class FakeBrandLogoStore : IBrandLogoStore
{
    public bool IsConfigured { get; init; } = true;

    /// <summary>Every stored logo, by address.</summary>
    public Dictionary<string, byte[]> Logos { get; } = [];

    public Task<string> SaveAsync(int brandId, byte[] webp, CancellationToken ct)
    {
        var url = $"https://logos.test/brand-logos/{brandId}/{Guid.NewGuid():N}.webp";
        Logos[url] = webp;
        return Task.FromResult(url);
    }

    public Task DeleteOthersAsync(int brandId, string keepUrl, CancellationToken ct)
    {
        foreach (var url in Logos.Keys.Where(url => url.Contains($"/{brandId}/", StringComparison.Ordinal) && url != keepUrl).ToList())
            Logos.Remove(url);
        return Task.CompletedTask;
    }
}

public sealed class BrandAdminTests(DatabaseFixture database) : DatabaseTest(database)
{
    private const string Route = "/api/v1/admin/brands";

    private readonly DatabaseFixture _database = database;
    private readonly FakeBrandLogoStore _logos = new();
    private WebApplicationFactory<Program> _api = null!;
    private HttpClient _admin = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _api = Api(_logos);
        _admin = _api.CreateClient().SignInAsAdmin();
    }

    private WebApplicationFactory<Program> Api(IBrandLogoStore logos) =>
        ApiFactory.Create(_database.AppConnectionString, "Production",
            configureServices: services => services.Replace(ServiceDescriptor.Singleton(logos)));

    public override async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _api.DisposeAsync();
        await base.DisposeAsync();
    }

    private static byte[] Logo(int width, int height, SKEncodedImageFormat format = SKEncodedImageFormat.Png)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.Transparent);
        using (var canvas = new SKCanvas(bitmap))
            canvas.DrawRect(0, 0, width / 2f, height, new SKPaint { Color = SKColors.Crimson });
        using var image = SKImage.FromBitmap(bitmap);
        return image.Encode(format, 90).ToArray();
    }

    private Task<HttpResponseMessage> UploadAsync(int brandId, byte[] bytes, HttpClient? client = null)
    {
        var form = new MultipartFormDataContent { { new ByteArrayContent(bytes), "file", "logo.png" } };
        return (client ?? _admin).PutAsync($"{Route}/{brandId}/logo", form, Ct);
    }

    private async Task<List<BrandDto>> ActiveBrandsAsync() =>
        (await _api.CreateClient().GetFromJsonAsync<List<BrandDto>>("/api/v1/brands", Ct))!;

    [Fact]
    public async Task A_new_brand_gets_a_slug_from_its_name_and_shows_in_the_brand_list()
    {
        using var response = await _admin.PostAsJsonAsync(Route, new { name = "  Two Thin Coats " }, Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var brand = (await response.Content.ReadFromJsonAsync<BrandAdminDto>(Ct))!;
        Assert.Equal(("Two Thin Coats", "two-thin-coats", true, (string?)null), (brand.Name, brand.Slug, brand.IsActive, brand.LogoUrl));
        Assert.Contains(await ActiveBrandsAsync(), listed => listed.Id == brand.Id);
    }

    [Fact]
    public async Task A_name_or_slug_another_brand_has_is_409()
    {
        using var name = await _admin.PostAsJsonAsync(Route, new { name = "vallejo", slug = "vallejo-2" }, Ct);
        using var slug = await _admin.PostAsJsonAsync(Route, new { name = "Vallejo Two", slug = "citadel" }, Ct);

        Assert.Equal([HttpStatusCode.Conflict, HttpStatusCode.Conflict], [name.StatusCode, slug.StatusCode]);
    }

    [Theory]
    [InlineData("""{ "name": "" }""")]
    [InlineData("""{ "name": "Ok", "slug": "Not A Slug" }""")]
    [InlineData("""{ "name": "Ok", "slug": "double--hyphen" }""")]
    [InlineData("""{ "name": "Ok", "logoUrl": "http://insecure.test/logo.png" }""")]
    [InlineData("""{ "name": "Ok", "logoUrl": "not a url" }""")]
    public async Task An_invalid_brand_is_400(string body)
    {
        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        using var response = await _admin.PostAsync(Route, content, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task An_edit_renames_sets_a_hosted_logo_and_retires_a_brand()
    {
        var vallejo = BrandId("vallejo");
        var edit = new { name = "Acrylicos Vallejo", slug = "vallejo", logoUrl = "https://cdn.test/vallejo.svg", isActive = false };

        using var response = await _admin.PutAsJsonAsync($"{Route}/{vallejo}", edit, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var brand = (await response.Content.ReadFromJsonAsync<BrandAdminDto>(Ct))!;
        Assert.Equal(("Acrylicos Vallejo", "https://cdn.test/vallejo.svg", false), (brand.Name, brand.LogoUrl, brand.IsActive));
        Assert.DoesNotContain(await ActiveBrandsAsync(), listed => listed.Id == vallejo); // retired: out of the pickers
    }

    [Fact]
    public async Task Editing_a_brand_that_does_not_exist_is_404_and_taking_another_brands_name_is_409()
    {
        using var missing = await _admin.PutAsJsonAsync($"{Route}/999999", new { name = "X", isActive = true }, Ct);
        using var taken = await _admin.PutAsJsonAsync($"{Route}/{BrandId("vallejo")}", new { name = "Citadel", slug = "vallejo", isActive = true }, Ct);

        Assert.Equal([HttpStatusCode.NotFound, HttpStatusCode.Conflict], [missing.StatusCode, taken.StatusCode]);
    }

    [Fact]
    public async Task An_uploaded_logo_is_stored_as_WebP_no_larger_than_512_and_replaces_the_last_one()
    {
        var vallejo = BrandId("vallejo");
        using var first = await UploadAsync(vallejo, Logo(1200, 300));
        using var second = await UploadAsync(vallejo, Logo(64, 64, SKEncodedImageFormat.Jpeg));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK], [first.StatusCode, second.StatusCode]);
        var brand = (await second.Content.ReadFromJsonAsync<BrandAdminDto>(Ct))!;
        var stored = Assert.Single(_logos.Logos);
        Assert.Equal(stored.Key, brand.LogoUrl);
        Assert.Equal(brand.LogoUrl, (await ActiveBrandsAsync()).Single(listed => listed.Id == vallejo).LogoUrl);

        using var codec = SKCodec.Create(new SKMemoryStream(stored.Value));
        Assert.Equal(SKEncodedImageFormat.Webp, codec.EncodedFormat);
        Assert.Equal((64, 64), (codec.Info.Width, codec.Info.Height)); // a small logo is not enlarged
    }

    [Fact]
    public async Task A_wide_logo_keeps_its_shape()
    {
        using var response = await UploadAsync(BrandId("citadel"), Logo(1200, 300));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var codec = SKCodec.Create(new SKMemoryStream(Assert.Single(_logos.Logos).Value));
        Assert.Equal((512, 128), (codec.Info.Width, codec.Info.Height));
    }

    [Fact]
    public async Task A_file_that_is_not_an_image_or_too_small_is_400_and_an_unknown_brand_is_404()
    {
        using var text = await UploadAsync(BrandId("vallejo"), "not an image, just some text that is long enough"u8.ToArray().Concat(new byte[200]).ToArray());
        using var tiny = await UploadAsync(BrandId("vallejo"), Logo(16, 16));
        using var missing = await UploadAsync(999999, Logo(100, 100));

        Assert.Equal([HttpStatusCode.BadRequest, HttpStatusCode.BadRequest, HttpStatusCode.NotFound], [text.StatusCode, tiny.StatusCode, missing.StatusCode]);
        Assert.Empty(_logos.Logos);
    }

    [Fact]
    public async Task Uploading_a_logo_without_a_storage_account_is_503()
    {
        await using var api = Api(new FakeBrandLogoStore { IsConfigured = false });
        using var admin = api.CreateClient().SignInAsAdmin();

        using var response = await UploadAsync(BrandId("vallejo"), Logo(100, 100), admin);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task The_brand_routes_are_for_Admins_only()
    {
        using var anonymous = _api.CreateClient();
        using var painter = _api.CreateClient().SignInAs("alice");
        foreach (var (client, expected) in new[] { (anonymous, HttpStatusCode.Unauthorized), (painter, HttpStatusCode.Forbidden) })
        {
            using var create = await client.PostAsJsonAsync(Route, new { name = "X" }, Ct);
            using var edit = await client.PutAsJsonAsync($"{Route}/1", new { name = "X", isActive = true }, Ct);
            using var logo = await UploadAsync(1, Logo(100, 100), client);

            using var list = await client.GetAsync(Route, Ct);

            Assert.Equal([expected, expected, expected, expected], [create.StatusCode, edit.StatusCode, logo.StatusCode, list.StatusCode]);
        }
    }

    [Fact]
    public async Task The_Admin_list_has_every_brand_by_name_and_keeps_a_retired_one()
    {
        var vallejo = BrandId("vallejo");
        using var retire = await _admin.PutAsJsonAsync($"{Route}/{vallejo}", new { name = "Vallejo", slug = "vallejo", isActive = false }, Ct);
        Assert.Equal(HttpStatusCode.OK, retire.StatusCode);

        var all = (await _admin.GetFromJsonAsync<List<BrandAdminDto>>(Route, Ct))!;

        Assert.Equal(all.Select(brand => brand.Name).Order(StringComparer.OrdinalIgnoreCase), all.Select(brand => brand.Name));
        Assert.False(all.Single(brand => brand.Id == vallejo).IsActive);
        Assert.Contains(all, brand => brand.IsActive);
        Assert.DoesNotContain(await ActiveBrandsAsync(), brand => brand.Id == vallejo); // the pickers still leave it out
    }
}

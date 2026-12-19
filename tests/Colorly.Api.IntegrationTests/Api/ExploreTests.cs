using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Colorly.Api.Common.Contracts;
using Colorly.Api.Features.Explore;
using Colorly.Api.Features.Paints;
using Colorly.Api.IntegrationTests.Database;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Colorly.Api.IntegrationTests.Api;

public sealed class ExploreTests(DatabaseFixture database) : DatabaseTest(database)
{
    private const string Paints = "/api/v1/paints";
    private const string Inventory = "/api/v1/users/me/inventory";
    private const string Favorites = "/api/v1/users/me/favorite-paints";

    private readonly DatabaseFixture _database = database;
    private WebApplicationFactory<Program> _api = null!;
    private HttpClient _anonymous = null!;
    private HttpClient _alice = null!;
    private HttpClient _bob = null!;
    private HttpClient _admin = null!;
    private int _vallejo, _citadel;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        Start();
        (_vallejo, _citadel) = (BrandId("vallejo"), BrandId("citadel"));
    }

    private void Start(IReadOnlyDictionary<string, string>? settings = null)
    {
        _api?.Dispose();
        // Exploring is not Admin-only, so it must work outside Development.
        _api = ApiFactory.Create(_database.AppConnectionString, "Production", settings: settings);
        _anonymous = _api.CreateClient();
        _alice = _api.CreateClient().SignInAs("alice");
        _bob = _api.CreateClient().SignInAs("bob");
        _admin = _api.CreateClient().SignInAsAdmin();
    }

    private async Task<T> GetAsync<T>(HttpClient client, string path) => (await client.GetFromJsonAsync<T>(path, Ct))!;

    private async Task<PaintListPage> ListAsync(HttpClient client, string query = "") =>
        await GetAsync<PaintListPage>(client, Paints + query);

    private static string[] Names(PaintListPage page) => [.. page.Items.Select(item => item.Name)];

    private async Task<HttpStatusCode> SendAsync(HttpClient client, HttpMethod method, string path)
    {
        using var response = await client.SendAsync(new HttpRequestMessage(method, path), Ct);
        return response.StatusCode;
    }

    private async Task<HttpStatusCode> StatusAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, Ct);
        return response.StatusCode;
    }

    private async Task<PaintDto> CreateAsync(string name, (int R, int G, int B) rgb, string code, string? category = null)
    {
        using var response = await _admin.PostAsJsonAsync(Paints, new Dictionary<string, object?>
        {
            ["brandId"] = _vallejo,
            ["name"] = name,
            ["rgbR"] = rgb.R,
            ["rgbG"] = rgb.G,
            ["rgbB"] = rgb.B,
            ["hexCode"] = $"#{rgb.R:x2}{rgb.G:x2}{rgb.B:x2}",
            ["brandCode"] = code,
            ["category"] = category
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PaintDto>(Ct))!;
    }

    // ---- the two levels above the paints: brands, then a brand's categories ----

    [Fact]
    public async Task The_first_level_lists_every_brand_with_its_counts_to_anyone()
    {
        UpsertPaint(_vallejo, "White", (255, 255, 255), "70.951", category: "Model Color");
        UpsertPaint(_vallejo, "Clear", (250, 250, 250), "72.002", category: "Inks");
        UpsertPaint(_citadel, "Mephiston Red", (154, 17, 21), "21-03", category: "Base");

        var brands = await GetAsync<ExploreBrandDto[]>(_anonymous, "/api/v1/explore/brands");

        Assert.Equal(["AK", "Citadel", "Green Stuff World", "Monument", "Vallejo"], brands.Select(brand => brand.Name));
        var vallejo = brands.Single(brand => brand.Name == "Vallejo");
        Assert.Equal((_vallejo, 2, 2), (vallejo.Id, vallejo.PaintCount, vallejo.CategoryCount));
        Assert.Equal((0, 0), (brands[0].PaintCount, brands[0].CategoryCount));
    }

    [Fact]
    public async Task The_second_level_lists_the_brands_categories_with_counts_and_preview_colors()
    {
        UpsertPaint(_vallejo, "White", (255, 255, 255), "70.951", category: "Model Color");
        UpsertPaint(_vallejo, "Black", (0, 0, 0), "70.950", category: "Model Color");
        UpsertPaint(_vallejo, "Clear", (250, 250, 250), "72.002", category: "Inks");
        UpsertPaint(_vallejo, "Plain", (1, 2, 3));

        var page = await GetAsync<ExploreBrandPageDto>(_anonymous, $"/api/v1/explore/brands/{_vallejo}");

        Assert.Equal(("Vallejo", 4, 2), (page.Brand.Name, page.Brand.PaintCount, page.Brand.CategoryCount));
        Assert.Equal(["Inks", "Model Color"], page.Categories.Select(category => category.Name));
        var model = page.Categories.Single(category => category.Name == "Model Color");
        Assert.Equal(2, model.PaintCount);
        Assert.Equal(["#000000", "#FFFFFF"], model.SampleHexCodes); // in the brand's code order: 70.950, 70.951
    }

    [Fact]
    public async Task An_unknown_brand_is_404() =>
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(_anonymous, "/api/v1/explore/brands/999999"));

    [Fact]
    public async Task A_brand_id_below_1_is_400() =>
        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(_anonymous, "/api/v1/explore/brands/0"));

    [Fact]
    public async Task A_brand_without_categories_has_an_empty_list()
    {
        UpsertPaint(_citadel, "Plain", (1, 2, 3));

        var page = await GetAsync<ExploreBrandPageDto>(_anonymous, $"/api/v1/explore/brands/{_citadel}");

        Assert.Equal(1, page.Brand.PaintCount);
        Assert.Empty(page.Categories);
    }

    // ---- the third level: the paints, with filters ----

    [Fact]
    public async Task A_category_lists_its_paints_with_everything_a_card_shows()
    {
        UpsertPaint(_vallejo, "White", (255, 255, 255), "70.951", finish: "Matt", category: "Model Color");
        UpsertPaint(_vallejo, "Clear", (250, 250, 250), "72.002", category: "Inks");
        UpsertPaint(_citadel, "Base white", (240, 240, 240), "21-01", category: "Base");

        var page = await ListAsync(_anonymous, $"?brandId={_vallejo}&category=Model%20Color");

        var paint = Assert.Single(page.Items);
        Assert.Equal(1, page.Total);
        Assert.Equal(("White", "Vallejo", "70.951", "Model Color", "Matt", "White"),
            (paint.Name, paint.Brand, paint.BrandCode, paint.Category, paint.Finish, paint.ColorFamily));
        Assert.Equal("#FFFFFF", paint.HexCode);
        Assert.Null(paint.IsFavorite); // not signed in
    }

    [Fact]
    public async Task Paints_with_no_color_are_found_with_colorFamily_None_in_every_list()
    {
        var varnish = UpsertPaint(_vallejo, "Matt Varnish", (0, 0, 0), "70.520", category: "Auxiliary Products");
        var thinner = UpsertPaint(_vallejo, "Thinner", (0, 0, 0), "71.261", category: "Auxiliary Products");
        UpsertPaint(_vallejo, "Matt Red", (200, 0, 0), "70.001", category: "Model Color");
        Admin.Execute("UPDATE Paints SET HexCode = NULL, RgbR = NULL, RgbG = NULL, RgbB = NULL, LabL = NULL, LabA = NULL, LabB = NULL WHERE Id IN (@varnish, @thinner)", new { varnish, thinner });
        await SendAsync(_alice, HttpMethod.Put, $"{Favorites}/{varnish}");
        await SendAsync(_alice, HttpMethod.Put, $"{Inventory}/{varnish}");

        Assert.Equal(["Matt Varnish", "Thinner"], Names(await ListAsync(_anonymous, "?colorFamily=None&sort=name")));
        Assert.Equal(["Thinner"], Names(await ListAsync(_anonymous, "?colorFamily=none&q=thinner")));
        Assert.Equal(["Matt Red"], Names(await ListAsync(_anonymous, "?colorFamily=Red")));
        Assert.Equal(["Matt Varnish"], (await GetAsync<PaginatedPaints>(_alice, Favorites + "?colorFamily=None")).Items.Select(item => item.Name));
        Assert.Equal(["Matt Varnish"], (await GetAsync<Colorly.Api.Features.Inventory.PaginatedInventory>(_alice, Inventory + "?colorFamily=None")).Items.Select(item => item.Name));
    }

    [Fact]
    public async Task Filters_combine()
    {
        UpsertPaint(_vallejo, "Matt Red", (200, 0, 0), "70.001", finish: "Matt", category: "Model Color");
        UpsertPaint(_vallejo, "Gloss Red", (190, 0, 0), "70.002", finish: "Gloss", category: "Model Color");
        UpsertPaint(_vallejo, "Matt Blue", (0, 0, 200), "70.003", finish: "Matt", category: "Model Color");
        UpsertPaint(_vallejo, "Game Red", (180, 0, 0), "72.001", finish: "Matt", category: "Game Color");
        var old = UpsertPaint(_citadel, "Old Red", (170, 0, 0), "21-09", finish: "Matt");
        Admin.Execute("UPDATE Paints SET IsDiscontinued = 1 WHERE Id = @old", new { old });

        Assert.Equal(["Matt Red"], Names(await ListAsync(_anonymous, "?brandId=" + _vallejo + "&category=Model Color&finish=matt&colorFamily=red")));
        Assert.Equal(["Game Red", "Gloss Red", "Matt Red", "Old Red"], Names(await ListAsync(_anonymous, "?colorFamily=RED&sort=name")));
        Assert.Equal(["Old Red"], Names(await ListAsync(_anonymous, "?discontinued=true")));
        Assert.Equal(3, (await ListAsync(_anonymous, "?discontinued=false&colorFamily=red")).Total);
        Assert.Equal(["Gloss Red", "Matt Red"], Names(await ListAsync(_anonymous, "?q=red&brandId=" + _vallejo + "&category=model color&sort=name")));
        Assert.Equal(["Matt Blue"], Names(await ListAsync(_anonymous, "?q=70.003")));
        Assert.Equal(["Matt Blue"], Names(await ListAsync(_anonymous, "?q=70003")));
        Assert.Equal(["Old Red"], Names(await ListAsync(_anonymous, "?brand=citadel")));
    }

    [Fact]
    public async Task Pages_come_with_the_total_and_in_a_steady_order()
    {
        foreach (var n in Enumerable.Range(1, 5))
            UpsertPaint(_vallejo, $"Paint {n}", (10, 20, 30 + n), $"70.00{n}");

        var first = await ListAsync(_anonymous, $"?brandId={_vallejo}&skip=0&take=2");
        var second = await ListAsync(_anonymous, $"?brandId={_vallejo}&skip=2&take=2");
        var last = await ListAsync(_anonymous, $"?brandId={_vallejo}&skip=4&take=2");
        var past = await ListAsync(_anonymous, $"?brandId={_vallejo}&skip=10&take=2");

        Assert.Equal(["Paint 1", "Paint 2"], Names(first));
        Assert.Equal(["Paint 3", "Paint 4"], Names(second));
        Assert.Equal(["Paint 5"], Names(last));
        Assert.All(new[] { first, second, last, past }, page => Assert.Equal(5, page.Total));
        Assert.Empty(past.Items);
    }

    [Fact]
    public async Task Newest_puts_the_paint_added_last_first_and_says_when_it_was_added()
    {
        var first = UpsertPaint(_vallejo, "First in", (10, 10, 10), "70.010");
        var second = UpsertPaint(_vallejo, "Second in", (20, 20, 20), "70.020");
        var third = UpsertPaint(_citadel, "Third in", (30, 30, 30), "21-30");
        Admin.Execute("UPDATE Paints SET CreatedAt = @at WHERE Id = @id", new { at = new DateTime(2026, 1, 1, 8, 0, 0), id = first });
        Admin.Execute("UPDATE Paints SET CreatedAt = @at WHERE Id = @id", new { at = new DateTime(2026, 3, 1, 8, 0, 0), id = third });
        Admin.Execute("UPDATE Paints SET CreatedAt = @at WHERE Id = @id", new { at = new DateTime(2026, 2, 1, 8, 0, 0), id = second });

        var page = await ListAsync(_anonymous, "?sort=newest");

        Assert.Equal(["Third in", "Second in", "First in"], Names(page));
        Assert.Equal(new DateTimeOffset(2026, 3, 1, 8, 0, 0, TimeSpan.Zero), page.Items[0].CreatedAt);
        Assert.Equal(["Second in", "First in"], Names(await ListAsync(_anonymous, "?brandId=" + _vallejo + "&sort=newest")));
    }

    [Theory]
    [InlineData("colorFamily=Teal")]
    [InlineData("sort=random")]
    [InlineData("take=0")]
    [InlineData("take=101")]
    [InlineData("skip=-1")]
    [InlineData("brandId=0")]
    [InlineData("q=01234567890123456789012345678901234567890123456789012345678901234")]
    public async Task Bad_filters_are_400(string query) =>
        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(_anonymous, $"{Paints}?{query}"));

    [Fact]
    public async Task Blank_filters_are_ignored()
    {
        UpsertPaint(_vallejo, "White", (255, 255, 255), "70.951");

        var page = await ListAsync(_anonymous, "?q=%20&category=&finish=%20&colorFamily=&sort=");

        Assert.Equal(1, page.Total);
    }

    // ---- the signed-in caller's marks ----

    [Fact]
    public async Task A_signed_in_caller_sees_which_paints_are_favorites_and_in_Existences_and_nobody_elses_marks()
    {
        var red = UpsertPaint(_vallejo, "Red", (200, 0, 0), "70.001");
        var blue = UpsertPaint(_vallejo, "Blue", (0, 0, 200), "70.002");
        await SendAsync(_alice, HttpMethod.Put, $"{Favorites}/{red}");
        await SendAsync(_alice, HttpMethod.Put, $"{Inventory}/{red}");
        await SendAsync(_alice, HttpMethod.Put, $"{Inventory}/{blue}");

        // The anonymous page is read first, so the cache holds it when Alice and Bob ask.
        var anonymous = await ListAsync(_anonymous);
        var alice = (await ListAsync(_alice)).Items.ToDictionary(item => item.Name);
        var bob = (await ListAsync(_bob)).Items.ToDictionary(item => item.Name);
        var anonymousAgain = await ListAsync(_anonymous);

        Assert.All(anonymous.Items.Concat(anonymousAgain.Items), item => Assert.Equal((null, null), (item.IsFavorite, item.InExistences)));
        Assert.Equal((true, true), (alice["Red"].IsFavorite, alice["Red"].InExistences));
        Assert.Equal((false, true), (alice["Blue"].IsFavorite, alice["Blue"].InExistences));
        Assert.All(bob.Values, item => Assert.Equal((false, false), (item.IsFavorite, item.InExistences)));
    }

    [Fact]
    public async Task Only_mine_and_only_favorites_filter_the_catalog_for_a_signed_in_caller()
    {
        var both = UpsertPaint(_vallejo, "Both", (200, 0, 0), "1");
        var favorite = UpsertPaint(_vallejo, "Favorite", (190, 0, 0), "2");
        UpsertPaint(_vallejo, "Neither", (180, 0, 0), "3");
        await SendAsync(_alice, HttpMethod.Put, $"{Favorites}/{both}");
        await SendAsync(_alice, HttpMethod.Put, $"{Favorites}/{favorite}");
        await SendAsync(_alice, HttpMethod.Put, $"{Inventory}/{both}");

        Assert.Equal(["Both"], Names(await ListAsync(_alice, "?owned=true")));
        Assert.Equal(["Favorite", "Neither"], Names(await ListAsync(_alice, "?owned=false")));
        Assert.Equal(["Both", "Favorite"], Names(await ListAsync(_alice, "?favorite=true")));
        Assert.Equal(["Favorite"], Names(await ListAsync(_alice, "?favorite=true&owned=false")));
        Assert.Equal(0, (await ListAsync(_bob, "?owned=true")).Total);
    }

    [Theory]
    [InlineData("owned=true")]
    [InlineData("favorite=true")]
    [InlineData("owned=false")]
    public async Task Only_mine_needs_a_signed_in_caller(string query) =>
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(_anonymous, $"{Paints}?{query}"));

    // ---- Existences and Favorites take the same filters ----

    [Fact]
    public async Task Existences_are_filtered_and_sorted_like_Explore_and_a_bad_filter_is_400()
    {
        var red = UpsertPaint(_vallejo, "Red", (200, 0, 0), "70.001", finish: "Matt", category: "Model Color");
        var blue = UpsertPaint(_citadel, "Blue", (0, 0, 200), "21-01", finish: "Gloss", category: "Base");
        var green = UpsertPaint(_vallejo, "Green", (0, 160, 0), "70.003", finish: "Matt", category: "Game Color");
        foreach (var id in new[] { red, blue, green })
            await SendAsync(_alice, HttpMethod.Put, $"{Inventory}/{id}");
        await SendAsync(_alice, HttpMethod.Put, $"{Favorites}/{green}");
        await SendAsync(_bob, HttpMethod.Put, $"{Inventory}/{red}");

        static string[] Of(Colorly.Api.Features.Inventory.PaginatedInventory page) => [.. page.Items.Select(item => item.Name)];
        async Task<string[]> Existences(string query) => Of((await GetAsync<Colorly.Api.Features.Inventory.PaginatedInventory>(_alice, Inventory + query)));

        Assert.Equal(["Blue", "Green", "Red"], await Existences("?sort=name"));
        Assert.Equal(["Green", "Red"], await Existences($"?brandId={_vallejo}&sort=name"));
        Assert.Equal(["Green"], await Existences("?favorite=true"));
        Assert.Equal(["Blue", "Red"], await Existences("?favorite=false&sort=name"));
        Assert.Equal(["Red"], await Existences("?category=model%20color"));
        Assert.Equal(["Blue"], await Existences("?colorFamily=blue"));
        Assert.Equal(["Green", "Red"], await Existences("?finish=MATT&sort=name"));
        Assert.Equal(["Red", "Green", "Blue"], await Existences("?sort=color"));
        Assert.Equal(["Green"], await Existences("?q=70.003"));
        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(_alice, Inventory + "?colorFamily=Teal"));

        var item = (await GetAsync<Colorly.Api.Features.Inventory.PaginatedInventory>(_alice, Inventory + "?q=green")).Items.Single();
        Assert.Equal(("Matt", "Green"), (item.Finish, item.ColorFamily));
    }

    [Fact]
    public async Task Favorites_are_filtered_and_sorted_like_Explore_and_can_be_limited_to_what_I_own()
    {
        var red = UpsertPaint(_vallejo, "Red", (200, 0, 0), "70.001", finish: "Matt", category: "Model Color");
        var blue = UpsertPaint(_citadel, "Blue", (0, 0, 200), "21-01", finish: "Gloss", category: "Base");
        foreach (var id in new[] { red, blue })
            await SendAsync(_alice, HttpMethod.Put, $"{Favorites}/{id}");
        await SendAsync(_alice, HttpMethod.Put, $"{Inventory}/{red}");

        async Task<string[]> Mine(string query) => [.. (await GetAsync<PaginatedPaints>(_alice, Favorites + query)).Items.Select(item => item.Name)];

        Assert.Equal(["Blue", "Red"], await Mine("?sort=name"));
        Assert.Equal(["Red"], await Mine("?owned=true"));
        Assert.Equal(["Blue"], await Mine("?owned=false"));
        Assert.Equal(["Blue"], await Mine("?brandId=" + _citadel));
        Assert.Equal(["Red"], await Mine("?finish=matt"));
        Assert.Equal(["Blue"], await Mine("?colorFamily=Blue&q=bl"));
        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(_alice, Favorites + "?sort=random"));
    }

    // ---- caching ----

    [Fact]
    public async Task An_anonymous_response_can_be_reused_for_a_short_while_and_revalidated_with_its_ETag()
    {
        UpsertPaint(_vallejo, "White", (255, 255, 255), "70.951", category: "Model Color");

        foreach (var path in new[] { "/api/v1/explore/brands", $"/api/v1/explore/brands/{_vallejo}", Paints })
        {
            using var first = await _anonymous.GetAsync(path, Ct);
            var etag = first.Headers.ETag;

            Assert.NotNull(etag);
            Assert.True(etag.IsWeak);
            Assert.True(first.Headers.CacheControl!.Public);
            Assert.Equal(TimeSpan.FromSeconds(60), first.Headers.CacheControl.MaxAge);
            Assert.Contains("stale-while-revalidate=300", first.Headers.CacheControl.ToString());
            Assert.Contains("Authorization", first.Headers.Vary);

            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.IfNoneMatch.Add(etag);
            using var again = await _anonymous.SendAsync(request, Ct);

            Assert.Equal(HttpStatusCode.NotModified, again.StatusCode);
            Assert.Empty(await again.Content.ReadAsByteArrayAsync(Ct));
            Assert.Equal(etag, again.Headers.ETag);
        }
    }

    [Fact]
    public async Task A_different_ETag_gets_the_full_response_and_a_signed_in_response_is_private()
    {
        UpsertPaint(_vallejo, "White", (255, 255, 255), "70.951");

        using var stale = new HttpRequestMessage(HttpMethod.Get, Paints);
        stale.Headers.IfNoneMatch.Add(new EntityTagHeaderValue("\"old\"", isWeak: true));
        using var full = await _anonymous.SendAsync(stale, Ct);
        using var signedIn = await _alice.GetAsync(Paints, Ct);

        Assert.Equal(HttpStatusCode.OK, full.StatusCode);
        Assert.NotEmpty(await full.Content.ReadAsByteArrayAsync(Ct));
        Assert.True(signedIn.Headers.CacheControl!.Private);
        Assert.True(signedIn.Headers.CacheControl.NoCache);
        Assert.False(signedIn.Headers.CacheControl.Public);
    }

    [Fact]
    public async Task Errors_are_not_cacheable()
    {
        using var notFound = await _anonymous.GetAsync("/api/v1/explore/brands/999999", Ct);
        using var invalid = await _anonymous.GetAsync($"{Paints}?take=0", Ct);

        Assert.Null(notFound.Headers.ETag);
        Assert.Null(invalid.Headers.ETag);
    }

    [Fact]
    public async Task A_browse_page_comes_from_the_cache_until_the_catalog_is_edited_through_the_API()
    {
        var white = UpsertPaint(_vallejo, "White", (255, 255, 255), "70.951", category: "Model Color");
        var first = await ListAsync(_anonymous);
        var filtered = await ListAsync(_anonymous, $"?brandId={_vallejo}&category=Model%20Color&colorFamily=white");

        // Changed behind the API's back: the cache has no way to know, so it still answers with what it has.
        Admin.Execute("UPDATE Paints SET Name = 'Renamed' WHERE Id = @white", new { white });
        UpsertPaint(_vallejo, "Black", (0, 0, 0), "70.950", category: "Inks");

        Assert.Equal(["White"], Names(await ListAsync(_anonymous)));
        Assert.Equal(["White"], Names(await ListAsync(_anonymous, $"?brandId={_vallejo}&category=Model%20Color&colorFamily=white")));
        Assert.Equal((1, 1), (first.Total, filtered.Total));

        // An edit through the API clears it.
        await CreateAsync("Added", (10, 10, 10), "70.999", "Game Color");

        Assert.Equal(["Added", "Black", "Renamed"], Names(await ListAsync(_anonymous)).Order());
    }

    [Fact]
    public async Task The_brand_and_category_levels_are_read_fresh_because_they_cost_milliseconds_and_browsers_already_reuse_them()
    {
        UpsertPaint(_vallejo, "White", (255, 255, 255), "70.951", category: "Model Color");
        Assert.Equal(1, (await GetAsync<ExploreBrandDto[]>(_anonymous, "/api/v1/explore/brands")).Single(brand => brand.Id == _vallejo).PaintCount);
        Assert.Single((await GetAsync<ExploreBrandPageDto>(_anonymous, $"/api/v1/explore/brands/{_vallejo}")).Categories);

        UpsertPaint(_vallejo, "Clear", (250, 250, 250), "72.002", category: "Inks");

        Assert.Equal(2, (await GetAsync<ExploreBrandDto[]>(_anonymous, "/api/v1/explore/brands")).Single(brand => brand.Id == _vallejo).PaintCount);
        Assert.Equal(["Inks", "Model Color"],
            (await GetAsync<ExploreBrandPageDto>(_anonymous, $"/api/v1/explore/brands/{_vallejo}")).Categories.Select(category => category.Name));
    }

    [Theory]
    [InlineData("?q=white")]            // free text: a key per search term
    [InlineData("?take=50")]            // not the app's page size
    [InlineData("?skip=1&take=20")]     // not aligned to a page
    [InlineData("?owned=false")]        // personal: depends on one user's list
    public async Task Only_the_pages_a_browsing_user_repeats_are_cached(string query)
    {
        UpsertPaint(_vallejo, "White", (255, 255, 255), "70.951");
        var second = UpsertPaint(_vallejo, "White two", (250, 250, 250), "70.952");
        var client = query.StartsWith("?owned") ? _alice : _anonymous;
        await ListAsync(client, query);

        Admin.Execute("UPDATE Paints SET Name = 'Whiter' WHERE Id = @second", new { second });

        Assert.Contains("Whiter", Names(await ListAsync(client, query)));
    }

    [Fact]
    public async Task An_empty_page_is_not_kept_so_made_up_filters_cannot_add_cache_keys()
    {
        Assert.Empty((await ListAsync(_anonymous, "?category=Nothing%20here")).Items);

        UpsertPaint(_vallejo, "White", (255, 255, 255), "70.951", category: "Nothing here");

        // Had the empty page been cached, this would still be empty.
        Assert.Equal(["White"], Names(await ListAsync(_anonymous, "?category=Nothing%20here")));
    }

    [Fact]
    public async Task Editing_a_paint_through_the_API_clears_the_cache_too()
    {
        var created = await CreateAsync("Before", (200, 0, 0), "70.001");
        await ListAsync(_anonymous);

        using var response = await _admin.PutAsJsonAsync($"{Paints}/{created.Id}", new Dictionary<string, object?>
        {
            ["brandId"] = _vallejo,
            ["name"] = "After",
            ["rgbR"] = 200,
            ["rgbG"] = 0,
            ["rgbB"] = 0,
            ["hexCode"] = "#c80000",
            ["brandCode"] = "70.001",
            ["isDiscontinued"] = true
        }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await ListAsync(_anonymous);
        Assert.Equal(("After", true), (page.Items.Single().Name, page.Items.Single().IsDiscontinued));
    }

    [Fact]
    public async Task A_cached_page_expires_on_its_own_so_changes_made_elsewhere_still_show_up()
    {
        Start(new Dictionary<string, string> { ["Caching:CatalogTtlSeconds"] = "1" });
        var white = UpsertPaint(_vallejo, "White", (255, 255, 255), "70.951");
        Assert.Equal(["White"], Names(await ListAsync(_anonymous)));

        Admin.Execute("UPDATE Paints SET Name = 'Renamed' WHERE Id = @white", new { white });
        Assert.Equal(["White"], Names(await ListAsync(_anonymous)));

        await Task.Delay(TimeSpan.FromSeconds(1.5), Ct);

        Assert.Equal(["Renamed"], Names(await ListAsync(_anonymous)));
    }

    [Fact]
    public async Task Different_filters_and_pages_are_cached_separately()
    {
        UpsertPaint(_vallejo, "Red", (200, 0, 0), "70.001");
        UpsertPaint(_vallejo, "Blue", (0, 0, 200), "70.002");

        Assert.Equal(["Red"], Names(await ListAsync(_anonymous, "?colorFamily=red")));
        Assert.Equal(["Blue"], Names(await ListAsync(_anonymous, "?colorFamily=blue")));
        Assert.Equal(["Red"], Names(await ListAsync(_anonymous, "?colorFamily=RED")));
        Assert.Equal(["Blue"], Names(await ListAsync(_anonymous, "?skip=1&take=1")));
        Assert.Equal(["Red", "Blue"], Names(await ListAsync(_anonymous)));
    }
}

using System.Net;
using System.Net.Http.Json;
using Colorly.Api.Common.Contracts;
using Colorly.Api.Features.Admin;
using Colorly.Api.Features.Inventory;
using Colorly.Api.Features.Paints;
using Colorly.Api.Features.System;
using Colorly.Api.IntegrationTests.Database;
using Colorly.Core;
using Colorly.Core.Search;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace Colorly.Api.IntegrationTests.Api;

/// <summary>
/// Typo-tolerant search against a real Meilisearch, through the service and through the API. The database is the source of
/// truth, so each test arranges SQL first and then brings the index in line with it.
/// </summary>
public sealed class PaintSearchTests(DatabaseFixture database, MeilisearchFixture meilisearch) : DatabaseTest(database)
{
    private const string Down = "http://localhost:1";

    private readonly DatabaseFixture _database = database;
    private readonly List<WebApplicationFactory<Program>> _apis = [];
    private MeilisearchPaintSearch _search = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _search = CreateSearch(meilisearch.Url);
        await _search.ReindexAsync(Ct); // the database is empty: so is the index
    }

    public override async ValueTask DisposeAsync()
    {
        foreach (var api in _apis)
            await api.DisposeAsync();
        await base.DisposeAsync();
    }

    private MeilisearchPaintSearch CreateSearch(string url) => new(
        new MeilisearchState(new MeilisearchOptions { Url = url, MasterKey = MeilisearchFixture.MasterKey, Timeout = TimeSpan.FromSeconds(2) }, TimeProvider.System),
        Admin, NullLogger<MeilisearchPaintSearch>.Instance);

    private HttpClient CreateApi(string? url = null, bool signedIn = true, string? serviceBus = null)
    {
        var api = ApiFactory.Create(_database.AppConnectionString, serviceBus: serviceBus ?? ApiFactory.UnreachableServiceBus, settings: new Dictionary<string, string>
        {
            ["Meilisearch:Url"] = url ?? meilisearch.Url,
            ["Meilisearch:MasterKey"] = MeilisearchFixture.MasterKey
        });
        _apis.Add(api);
        var client = api.CreateClient();
        return signedIn ? client.SignInAs("painter-1") : client;
    }

    private async Task<IReadOnlyList<int>> FindAsync(string text, int? brandId = null, string? category = null) =>
        await _search.FindAsync(new PaintSearchRequest(text, brandId, Category: category), Ct) ?? throw new InvalidOperationException("Search was unavailable.");

    private async Task<List<int>> ListAsync(HttpClient client, string query) =>
        (await client.GetFromJsonAsync<PaginatedPaints>($"/api/v1/paints?{query}", Ct))!.Items.Select(paint => paint.Id).ToList();

    // ---- the search service ----

    [Fact]
    public async Task Finds_a_paint_despite_a_typo_in_its_name()
    {
        var leadbelcher = UpsertPaint(BrandId("citadel"), "Leadbelcher", (136, 139, 141));
        var mephiston = UpsertPaint(BrandId("citadel"), "Mephiston Red", (154, 17, 22));
        await _search.ReindexAsync(Ct);

        Assert.Equal([leadbelcher], await FindAsync("Leadbelchr"));
        Assert.Equal([leadbelcher], await FindAsync("leadbelcher"));
        Assert.Equal([mephiston], await FindAsync("mephistn red"));
        Assert.Empty(await FindAsync("zzzzzz"));
    }

    [Fact]
    public async Task Finds_a_paint_when_a_short_word_is_missing_a_letter()
    {
        var skinTone = UpsertPaint(BrandId("vallejo"), "Skin Tone", (224, 180, 154));
        var gold = UpsertPaint(BrandId("vallejo"), "Gold", (212, 175, 55));
        UpsertPaint(BrandId("vallejo"), "Bone White", (240, 235, 220));
        await _search.ReindexAsync(Ct);

        Assert.Contains(skinTone, await FindAsync("skn tone"));
        Assert.Equal(gold, (await FindAsync("gld"))[0]);
        Assert.DoesNotContain(skinTone, await FindAsync("gld"));
    }

    [Fact]
    public async Task Finds_a_paint_by_its_spanish_name_and_by_its_brand()
    {
        var white = UpsertPaint(BrandId("vallejo"), "Dead White", (255, 255, 255), "70.951");
        Admin.Execute("UPDATE Paints SET NameEs = N'Blanco Muerto' WHERE Id = @white", new { white });
        UpsertPaint(BrandId("citadel"), "Corax White", (250, 250, 250));
        await _search.ReindexAsync(Ct);

        Assert.Equal([white], await FindAsync("blanko muerto"));
        Assert.Equal([white], await FindAsync("vallejo white"));
    }

    [Theory]
    [InlineData("70.951")]
    [InlineData("70951")]
    [InlineData("70 951")]
    [InlineData("70.9")]
    [InlineData("vallejo 70.951")]
    public async Task Finds_a_paint_by_its_code_however_it_is_typed(string typed)
    {
        var white = UpsertPaint(BrandId("vallejo"), "Dead White", (255, 255, 255), "70.951");
        UpsertPaint(BrandId("vallejo"), "Gloss Varnish", (255, 255, 255), "70.510");
        await _search.ReindexAsync(Ct);

        Assert.Equal([white], await FindAsync(typed));
    }

    [Fact]
    public async Task A_code_is_not_a_typo_of_the_next_one()
    {
        UpsertPaint(BrandId("vallejo"), "Dead White", (255, 255, 255), "70.951");
        await _search.ReindexAsync(Ct);

        Assert.Empty(await FindAsync("70.952"));
        Assert.Empty(await FindAsync("70952"));
    }

    [Fact]
    public async Task Finds_a_paint_by_the_code_printed_on_one_of_its_bottles()
    {
        var varnish = UpsertPaint(BrandId("vallejo"), "Gloss Varnish", (255, 255, 255), "70.510", volumeMl: 17, packageCode: "70.510");
        UpsertPaint(BrandId("vallejo"), "Gloss Varnish", (255, 255, 255), "70.510", volumeMl: 60, packageCode: "73.510");
        await _search.ReindexAsync(Ct);

        Assert.Equal([varnish], await FindAsync("73.510"));
        Assert.Equal([varnish], await FindAsync("73510"));
    }

    [Fact]
    public async Task Ranks_the_paint_named_like_the_search_above_those_that_merely_contain_it()
    {
        UpsertPaint(BrandId("citadel"), "Dark Red Wash", (100, 10, 10));
        UpsertPaint(BrandId("citadel"), "Red Leather", (150, 50, 40));
        var red = UpsertPaint(BrandId("citadel"), "Red", (255, 0, 0));
        await _search.ReindexAsync(Ct);

        var found = await FindAsync("red");

        Assert.Equal(3, found.Count);
        Assert.Equal(red, found[0]);
    }

    [Fact]
    public async Task Applies_the_brand_and_category_inside_the_engine()
    {
        var vallejo = BrandId("vallejo");
        var model = UpsertPaint(vallejo, "White", (255, 255, 255), "70.951", category: "Model Color");
        var game = UpsertPaint(vallejo, "White", (250, 250, 250), "72.001", category: "Game Color");
        var citadel = UpsertPaint(BrandId("citadel"), "White Scar", (240, 240, 240), category: "Base");
        await _search.ReindexAsync(Ct);

        Assert.Equal(3, (await FindAsync("white")).Count);
        Assert.Equal([model], await FindAsync("white", vallejo, "model color"));
        Assert.Equal([game], await FindAsync("white", category: "Game Color"));
        Assert.Equal([citadel], await FindAsync("white", BrandId("citadel")));
        Assert.Empty(await FindAsync("white", BrandId("ak")));
    }

    [Fact]
    public async Task Syncing_a_paint_adds_it_changes_it_and_drops_it_when_it_is_removed()
    {
        var paint = UpsertPaint(BrandId("citadel"), "Leadbelcher", (136, 139, 141));
        var untouched = UpsertPaint(BrandId("citadel"), "Mephiston Red", (154, 17, 22));

        Assert.Empty(await FindAsync("leadbelcher")); // written to SQL Server only: the index does not know yet

        await _search.SyncAsync([paint], Ct);
        Assert.Equal([paint], await FindAsync("leadbelcher"));
        Assert.Empty(await FindAsync("mephiston")); // only the paint named was synced

        Admin.Execute("UPDATE Paints SET Name = N'Ironbreaker' WHERE Id = @paint", new { paint });
        await _search.SyncAsync([paint], Ct);
        Assert.Empty(await FindAsync("leadbelcher"));
        Assert.Equal([paint], await FindAsync("ironbreker"));

        Admin.Execute("UPDATE Paints SET IsDeleted = 1 WHERE Id = @paint", new { paint });
        await _search.SyncAsync([paint, untouched, 999_999], Ct);
        Assert.Empty(await FindAsync("ironbreaker"));
        Assert.Equal([untouched], await FindAsync("mephiston"));
    }

    [Fact]
    public async Task A_reindex_catches_up_whatever_the_index_missed_and_returns_the_count()
    {
        var first = UpsertPaint(BrandId("citadel"), "Leadbelcher", (136, 139, 141));
        await _search.ReindexAsync(Ct);
        var second = UpsertPaint(BrandId("citadel"), "Mephiston Red", (154, 17, 22));
        Admin.Execute("UPDATE Paints SET IsDeleted = 1 WHERE Id = @first", new { first });

        var indexed = await _search.ReindexAsync(Ct);

        Assert.Equal(1, indexed);
        Assert.Empty(await FindAsync("leadbelcher"));
        Assert.Equal([second], await FindAsync("mephiston"));
    }

    [Fact]
    public async Task Starting_up_fills_an_empty_index_and_leaves_a_filled_one_alone()
    {
        var paint = UpsertPaint(BrandId("citadel"), "Leadbelcher", (136, 139, 141));

        Assert.Equal(1, await _search.EnsureReadyAsync(fillWhenEmpty: true, Ct));
        Assert.Equal([paint], await FindAsync("leadbelcher"));

        UpsertPaint(BrandId("citadel"), "Mephiston Red", (154, 17, 22));
        Assert.Equal(0, await _search.EnsureReadyAsync(fillWhenEmpty: true, Ct));
        Assert.Empty(await FindAsync("mephiston")); // not empty, so not touched
    }

    [Fact]
    public async Task Answers_null_instead_of_failing_when_the_engine_is_down_and_never_throws_on_a_write()
    {
        var paint = UpsertPaint(BrandId("citadel"), "Leadbelcher", (136, 139, 141));
        var down = CreateSearch(Down);

        Assert.Null(await down.FindAsync(new PaintSearchRequest("leadbelcher"), Ct));
        await down.SyncAsync([paint], Ct); // logged, not thrown: SQL Server already has the paint
        await Assert.ThrowsAnyAsync<Exception>(() => down.ReindexAsync(Ct));
        Assert.Null(await _search.FindAsync(new PaintSearchRequest("  "), Ct)); // nothing to search for
    }

    // ---- the lists ----

    [Fact]
    public async Task Explore_finds_a_paint_despite_a_typo_and_still_applies_every_other_filter()
    {
        var leadbelcher = UpsertPaint(BrandId("citadel"), "Leadbelcher", (136, 139, 141), category: "Base", finish: "Metallic");
        UpsertPaint(BrandId("vallejo"), "Leadbelcher Grey", (130, 130, 130), category: "Model Color");
        await _search.ReindexAsync(Ct);
        var client = CreateApi();

        Assert.Equal(2, (await client.GetFromJsonAsync<PaginatedPaints>("/api/v1/paints?q=Leadbelchr", Ct))!.Total);
        Assert.Equal([leadbelcher], await ListAsync(client, "q=Leadbelchr&brand=citadel"));
        Assert.Equal([leadbelcher], await ListAsync(client, "q=Leadbelchr&category=base"));
        Assert.Equal([leadbelcher], await ListAsync(client, "q=Leadbelchr&finish=metallic"));
        Assert.Empty(await ListAsync(client, "q=Leadbelchr&brand=ak"));
    }

    [Fact]
    public async Task Explore_orders_by_how_well_it_matches_unless_another_sort_is_asked_for()
    {
        var citadel = BrandId("citadel");
        var contains = UpsertPaint(citadel, "Dark Red Wash", (100, 10, 10));
        var leather = UpsertPaint(citadel, "Red Leather", (150, 50, 40));
        var exact = UpsertPaint(citadel, "Red", (255, 0, 0));
        await _search.ReindexAsync(Ct);
        var client = CreateApi();

        var byMatch = await ListAsync(client, "q=red");
        var byName = await ListAsync(client, "q=red&sort=name");

        Assert.Equal(exact, byMatch[0]);
        Assert.Equal([contains, exact, leather], byName); // Dark Red Wash, Red, Red Leather
    }

    [Fact]
    public async Task Explore_pages_through_the_matches_and_counts_all_of_them()
    {
        var citadel = BrandId("citadel");
        for (var i = 1; i <= 5; i++)
            UpsertPaint(citadel, $"Red {i:00}", (200, i, i));
        UpsertPaint(citadel, "Blue", (0, 0, 255));
        await _search.ReindexAsync(Ct);
        var client = CreateApi();

        var page = await client.GetFromJsonAsync<PaginatedPaints>("/api/v1/paints?q=red&sort=name&skip=2&take=2", Ct);

        Assert.Equal(5, page!.Total);
        Assert.Equal(["Red 03", "Red 04"], page.Items.Select(paint => paint.Name));
    }

    [Fact]
    public async Task Explore_falls_back_to_the_plain_filter_when_the_engine_finds_nothing()
    {
        var leadbelcher = UpsertPaint(BrandId("citadel"), "Leadbelcher", (136, 139, 141));
        await _search.ReindexAsync(Ct);

        // "belcher" is the end of a word, not a prefix of one, so the engine finds nothing and SQL still can.
        Assert.Equal([leadbelcher], await ListAsync(CreateApi(), "q=belcher"));
    }

    [Fact]
    public async Task Explore_falls_back_to_the_plain_filter_when_the_index_is_empty()
    {
        var leadbelcher = UpsertPaint(BrandId("citadel"), "Leadbelcher", (136, 139, 141));
        // The paint was written to SQL Server and the index has never heard of it (a new engine, a lost volume).

        Assert.Equal([leadbelcher], await ListAsync(CreateApi(), "q=leadbelcher"));
    }

    [Fact]
    public async Task Explore_keeps_working_with_the_plain_filter_when_the_engine_is_down()
    {
        var leadbelcher = UpsertPaint(BrandId("citadel"), "Leadbelcher", (136, 139, 141));
        var client = CreateApi(Down);

        Assert.Equal([leadbelcher], await ListAsync(client, "q=belcher"));
        Assert.Equal([leadbelcher], await ListAsync(client, "q=leadbel"));
        Assert.Empty(await ListAsync(client, "q=Leadbelchr")); // no typo tolerance without the engine, but no error either
    }

    [Fact]
    public async Task Favorites_and_Existences_are_typo_tolerant_too_and_only_show_your_own()
    {
        var mine = UpsertPaint(BrandId("citadel"), "Leadbelcher", (136, 139, 141));
        var notMine = UpsertPaint(BrandId("citadel"), "Leadbelcher Shade", (120, 120, 120));
        AddUser("painter-1");
        Execute("sp_AddFavoritePaint", new { UserId = "painter-1", PaintId = mine });
        Execute("sp_AddToInventory", new { UserId = "painter-1", PaintId = mine });
        await _search.ReindexAsync(Ct);
        var client = CreateApi();

        var favorites = await client.GetFromJsonAsync<PaginatedPaints>("/api/v1/users/me/favorite-paints?q=Leadbelchr", Ct);
        var existences = await client.GetFromJsonAsync<PaginatedInventory>("/api/v1/users/me/inventory?q=Leadbelchr", Ct);
        var none = await client.GetFromJsonAsync<PaginatedPaints>("/api/v1/users/me/favorite-paints?q=Mephistn", Ct);

        Assert.Equal([mine], favorites!.Items.Select(paint => paint.Id));
        Assert.Equal([mine], existences!.Items.Select(item => item.PaintId));
        Assert.DoesNotContain(notMine, favorites.Items.Select(paint => paint.Id));
        Assert.Equal(0, none!.Total);
    }

    [Fact]
    public async Task A_signed_in_caller_still_gets_their_marks_on_search_results()
    {
        var paint = UpsertPaint(BrandId("citadel"), "Leadbelcher", (136, 139, 141));
        AddUser("painter-1");
        Execute("sp_AddFavoritePaint", new { UserId = "painter-1", PaintId = paint });
        await _search.ReindexAsync(Ct);

        var page = await CreateApi().GetFromJsonAsync<PaintListPage>("/api/v1/paints?q=Leadbelchr", Ct);

        var item = Assert.Single(page!.Items);
        Assert.Equal((true, false), (item.IsFavorite, item.InExistences));
    }

    // ---- keeping the index in step ----

    [Fact]
    public async Task A_paint_an_admin_creates_or_renames_is_searchable_at_once()
    {
        var admin = CreateApi().SignInAsAdmin();
        var citadel = BrandId("citadel");

        using var created = await admin.PostAsJsonAsync("/api/v1/paints",
            new { brandId = citadel, name = "Leadbelcher", hexCode = "#888B8D" }, Ct);
        var paint = (await created.Content.ReadFromJsonAsync<PaintWithPackagesDto>(Ct))!;
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal([paint.Id], await ListAsync(admin, "q=Leadbelchr"));

        using var renamed = await admin.PutAsJsonAsync($"/api/v1/paints/{paint.Id}",
            new { brandId = citadel, name = "Ironbreaker", hexCode = "#888B8D", isDiscontinued = false }, Ct);
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        Assert.Equal([paint.Id], await ListAsync(admin, "q=Ironbreker"));
        Assert.Empty(await ListAsync(admin, "q=Leadbelchr"));
    }

    [Fact]
    public async Task An_admin_save_succeeds_even_when_the_engine_is_down()
    {
        var admin = CreateApi(Down).SignInAsAdmin();

        using var created = await admin.PostAsJsonAsync("/api/v1/paints",
            new { brandId = BrandId("citadel"), name = "Leadbelcher", hexCode = "#888B8D" }, Ct);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(1, Count("Paints WHERE Name = N'Leadbelcher'"));
    }

    [Fact]
    public async Task Imported_paints_are_indexed_with_the_batch()
    {
        var batch = new ImportCatalogBatch(1,
        [
            new CatalogRow(2, "Vallejo", "Dead White", "70.951", "", "255", "255", "255", "", "", "Model Color", NameEs: "Blanco Muerto"),
            new CatalogRow(3, "Vallejo", "Mystery Brand Paint", "", "", "", "", "", "", "", "") with { Brand = "No such brand" }
        ]);
        AddUser("admin");
        var importId = (int)Query("sp_CreateCatalogImport", new { FileName = "paints.csv", TotalRows = 2, UserId = "admin" }).Single().ImportId;

        await CatalogImporter.ImportAsync(batch with { ImportId = importId }, lastAttempt: false, Admin, _search, TimeProvider.System,
            NullLogger.Instance, Ct);

        var white = Admin.ExecuteScalar<int>("SELECT Id FROM Paints WHERE Name = N'Dead White'");
        Assert.Equal([white], await FindAsync("blanko muerto"));
        Assert.Equal([white], await FindAsync("70951"));
        Assert.Empty(await FindAsync("mystery"));
    }

    [Fact]
    public async Task The_admin_reindex_rebuilds_the_index_from_the_database()
    {
        var paint = UpsertPaint(BrandId("citadel"), "Leadbelcher", (136, 139, 141)); // not in the index yet
        var admin = CreateApi().SignInAsAdmin();

        using var response = await admin.PostAsync("/api/v1/admin/search/reindex", null, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, (await response.Content.ReadFromJsonAsync<ReindexSearchResult>(Ct))!.Indexed);
        Assert.Equal([paint], await FindAsync("leadbelcher"));
    }

    [Fact]
    public async Task The_admin_reindex_is_for_admins_and_says_so_when_search_is_not_there()
    {
        using var notAdmin = await CreateApi().PostAsync("/api/v1/admin/search/reindex", null, Ct);
        using var anonymous = await CreateApi(signedIn: false).PostAsync("/api/v1/admin/search/reindex", null, Ct);
        using var down = await CreateApi(Down).SignInAsAdmin().PostAsync("/api/v1/admin/search/reindex", null, Ct);
        await using var unconfigured = ApiFactory.Create(_database.AppConnectionString);
        using var off = await unconfigured.CreateClient().SignInAsAdmin().PostAsync("/api/v1/admin/search/reindex", null, Ct);

        Assert.Equal(HttpStatusCode.Forbidden, notAdmin.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, down.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, off.StatusCode);
    }

    [Fact]
    public async Task The_admin_reindex_cannot_be_started_twice_in_a_row()
    {
        var admin = CreateApi().SignInAsAdmin();

        using var first = await admin.PostAsync("/api/v1/admin/search/reindex", null, Ct);
        using var second = await admin.PostAsync("/api/v1/admin/search/reindex", null, Ct);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, second.StatusCode);
    }

    [Fact]
    public async Task Without_a_search_engine_configured_the_plain_filter_does_all_the_work()
    {
        var leadbelcher = UpsertPaint(BrandId("citadel"), "Leadbelcher", (136, 139, 141));
        await using var unconfigured = ApiFactory.Create(_database.AppConnectionString);

        Assert.Equal([leadbelcher], await ListAsync(unconfigured.CreateClient(), "q=belcher"));
    }

    // ---- health ----

    [Fact]
    public async Task Readiness_reports_the_engine_but_never_fails_because_of_it()
    {
        var up = await ReadinessAsync(CreateApi(signedIn: false, serviceBus: _database.ServiceBusConnectionString));
        var down = await ReadinessAsync(CreateApi(Down, signedIn: false, serviceBus: _database.ServiceBusConnectionString));

        Assert.Equal(HttpStatusCode.OK, up.Status);
        Assert.Contains(new HealthCheckResultDto("search", "Healthy"), up.Body.Checks);
        Assert.Equal(HttpStatusCode.OK, down.Status);
        Assert.Contains(new HealthCheckResultDto("search", "Degraded"), down.Body.Checks);
        Assert.Equal("Degraded", down.Body.Status);
    }

    private static async Task<(HttpStatusCode Status, HealthResponse Body)> ReadinessAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/health/ready", Ct);
        return (response.StatusCode, (await response.Content.ReadFromJsonAsync<HealthResponse>(Ct))!);
    }
}

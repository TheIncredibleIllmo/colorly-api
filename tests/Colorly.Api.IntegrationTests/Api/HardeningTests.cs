using System.Net;
using System.Net.Http.Json;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.Limits;
using Colorly.Api.Common.RateLimiting;
using Colorly.Api.Features.Admin;
using Colorly.Api.IntegrationTests.Database;

namespace Colorly.Api.IntegrationTests.Api;

/// <summary>What a deployed API must refuse or limit: request floods, the test sign-in, full lists, and unrecorded Admin changes.</summary>
public sealed class HardeningTests(DatabaseFixture database) : DatabaseTest(database)
{
    private const string Catalog = "/api/v1/brands";
    private const string Azure = "WEBSITE_SITE_NAME";

    private readonly DatabaseFixture _database = database;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<HttpResponseMessage> GetFromAsync(HttpClient client, string forwardedFor)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Catalog);
        request.Headers.Add("X-Forwarded-For", forwardedFor);
        return await client.SendAsync(request, Ct);
    }

    [Fact]
    public async Task The_general_limit_is_per_visitor_address_and_says_when_to_come_back()
    {
        await using var api = ApiFactory.Create(_database.AppConnectionString, "Production",
            settings: new Dictionary<string, string> { [RateLimitSetup.VisitorSetting] = "2", [Azure] = "app-test" });
        using var client = api.CreateClient();

        // App Service appends the real address last, with its port; what comes before is whatever the visitor wrote.
        Assert.Equal(HttpStatusCode.OK, (await GetFromAsync(client, "1.1.1.1, 203.0.113.9:4001")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await GetFromAsync(client, "2.2.2.2, 203.0.113.9:4002")).StatusCode);
        using var limited = await GetFromAsync(client, "3.3.3.3, 203.0.113.9:4003");
        using var other = await GetFromAsync(client, "203.0.113.10:4001");

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.True(limited.Headers.RetryAfter?.Delta > TimeSpan.Zero);
        Assert.Equal("application/problem+json", limited.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
    }

    [Fact]
    public async Task Behind_Cloudflare_each_visitor_still_has_their_own_limit()
    {
        await using var api = ApiFactory.Create(_database.AppConnectionString, "Production",
            settings: new Dictionary<string, string> { [RateLimitSetup.VisitorSetting] = "1", [Azure] = "app-test" });
        using var client = api.CreateClient();

        async Task<HttpStatusCode> GetAsync(string from, string visitor)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, Catalog);
            request.Headers.Add("X-Forwarded-For", from);
            request.Headers.Add("CF-Connecting-IP", visitor);
            using var response = await client.SendAsync(request, Ct);
            return response.StatusCode;
        }

        // Two visitors through the same Cloudflare address.
        Assert.Equal(HttpStatusCode.OK, await GetAsync("172.68.1.1:4001", "203.0.113.9"));
        Assert.Equal(HttpStatusCode.OK, await GetAsync("172.68.1.1:4002", "203.0.113.10"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await GetAsync("172.68.1.1:4003", "203.0.113.9"));

        // Not through Cloudflare: the header is only what the visitor wrote.
        Assert.Equal(HttpStatusCode.OK, await GetAsync("198.51.100.7:4001", "1.1.1.1"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await GetAsync("198.51.100.7:4002", "2.2.2.2"));
    }

    [Fact]
    public async Task A_signed_in_user_has_their_own_limit_and_health_checks_have_none()
    {
        await using var api = ApiFactory.Create(_database.AppConnectionString, "Production",
            settings: new Dictionary<string, string> { [RateLimitSetup.VisitorSetting] = "1", [RateLimitSetup.UserSetting] = "2" });
        using var visitor = api.CreateClient();
        using var alice = api.CreateClient().SignInAs("alice");

        Assert.Equal(HttpStatusCode.OK, (await visitor.GetAsync(Catalog, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await visitor.GetAsync(Catalog, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await alice.GetAsync(Catalog, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await alice.GetAsync(Catalog, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await alice.GetAsync(Catalog, Ct)).StatusCode);
        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.OK, (await visitor.GetAsync("/health/live", Ct)).StatusCode);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public void The_test_sign_in_key_stops_the_API_from_starting_on_Azure(string environment)
    {
        var error = Assert.Throws<InvalidOperationException>(() => ApiFactory.Create(environment: environment,
            settings: new Dictionary<string, string>
            {
                [AuthSetup.E2EKeySetting] = "a-test-only-signing-key-of-32-chars-or-more",
                [Azure] = "app-test",
            }).CreateClient());

        Assert.Contains("Azure", error.Message);
    }

    [Fact]
    public async Task Answers_carry_the_security_headers_and_https_is_required_only_on_Azure()
    {
        await using var azure = ApiFactory.Create(environment: "Production", settings: new Dictionary<string, string> { [Azure] = "app-test" });
        await using var laptop = ApiFactory.Create();
        using var deployed = await azure.CreateClient().GetAsync("/version", Ct);
        using var local = await laptop.CreateClient().GetAsync("/version", Ct);

        Assert.Equal("nosniff", deployed.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("max-age=31536000", deployed.Headers.GetValues("Strict-Transport-Security").Single());
        Assert.Equal("nosniff", local.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.False(local.Headers.Contains("Strict-Transport-Security"));
    }

    [Fact]
    public async Task The_API_description_is_not_published_when_deployed()
    {
        await using var api = ApiFactory.Create(environment: "Production");
        using var client = api.CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/openapi/v1.json", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/scalar", Ct)).StatusCode);
    }

    [Fact]
    public async Task An_Admin_change_is_recorded_with_its_result_and_a_read_is_not()
    {
        await using var api = ApiFactory.Create(_database.AppConnectionString, "Production");
        using var admin = api.CreateClient().SignInAsAdmin();
        using var painter = api.CreateClient().SignInAs("alice");

        using var created = await admin.PostAsJsonAsync("/api/v1/admin/brands", new { name = "Scale75" }, Ct);
        using var refused = await admin.PostAsJsonAsync("/api/v1/admin/brands", new { name = "" }, Ct);
        using var read = await admin.GetAsync("/api/v1/admin/users", Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);

        var log = await admin.GetFromJsonAsync<PaginatedAdminActions>("/api/v1/admin/actions", Ct);
        using var forbidden = await painter.GetAsync("/api/v1/admin/actions", Ct);

        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(2, log!.Total);
        Assert.Equal([400, 201], log.Items.Select(item => item.StatusCode));
        Assert.All(log.Items, item =>
            Assert.Equal((TestSignIn.AdminId, "CreateBrand", "/api/v1/admin/brands"), (item.UserId, item.Action, item.Path)));
        Assert.All(log.Items, item => Assert.Equal(DateTimeKind.Utc, item.OccurredAt.Kind));
    }

    [Theory]
    [InlineData("favorite-paints", "UserFavorites", PersonalLimits.Favorites)]
    [InlineData("inventory", "UserPaintInventory", PersonalLimits.Existences)]
    public async Task A_full_list_refuses_a_new_paint_but_keeps_the_ones_it_has(string route, string table, int max)
    {
        var brand = BrandId("vallejo");
        var kept = UpsertPaint(brand, "Kept", (10, 20, 30));
        var extra = UpsertPaint(brand, "Extra", (30, 20, 10));
        AddUser("alice");
        Admin.Execute($"""
            INSERT INTO Paints (BrandId, Name, RgbR, RgbG, RgbB, LabL, LabA, LabB, HexCode)
            SELECT TOP ({max - 1}) @brand, CONCAT('Filler ', ROW_NUMBER() OVER (ORDER BY (SELECT NULL))), 1, 2, 3, 1, 1, 1, '#010203'
            FROM sys.all_columns a CROSS JOIN sys.all_columns b;
            INSERT INTO {table} (UserId, PaintId) SELECT 'alice', Id FROM Paints WHERE Id <> @extra;
            """, new { brand, extra });
        await using var api = ApiFactory.Create(_database.AppConnectionString, "Production");
        using var alice = api.CreateClient().SignInAs("alice");

        using var again = await alice.PutAsync($"/api/v1/users/me/{route}/{kept}", null, Ct);
        using var refused = await alice.PutAsync($"/api/v1/users/me/{route}/{extra}", null, Ct);

        Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal(max, Count($"{table} WHERE UserId = 'alice'"));
    }

    [Fact]
    public async Task The_501st_recipe_is_refused_until_one_is_deleted()
    {
        var paint = UpsertPaint(BrandId("vallejo"), "Red", (150, 20, 25));
        AddUser("alice");
        Admin.Execute($"INSERT INTO PaintRecipes (UserId, Name) SELECT TOP ({PersonalLimits.Recipes}) 'alice', 'Mix' FROM sys.all_columns;");
        await using var api = ApiFactory.Create(_database.AppConnectionString, "Production");
        using var alice = api.CreateClient().SignInAs("alice");
        var body = new { name = "One more", ingredients = new[] { new { paintId = paint, ratio = 1m, order = 1 } } };

        using var refused = await alice.PostAsJsonAsync("/api/v1/recipes", body, Ct);
        Admin.Execute("UPDATE TOP (1) PaintRecipes SET IsDeleted = 1 WHERE UserId = 'alice';");
        using var accepted = await alice.PostAsJsonAsync("/api/v1/recipes", body, Ct);

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);
    }
}

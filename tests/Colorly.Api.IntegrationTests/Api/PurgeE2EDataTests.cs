using System.Net;
using System.Net.Http.Json;
using Colorly.Api.Common.Identity;
using Colorly.Api.Features.Admin;
using Colorly.Api.IntegrationTests.Database;

namespace Colorly.Api.IntegrationTests.Api;

public sealed class PurgeE2EDataTests(DatabaseFixture database) : DatabaseTest(database)
{
    private const string E2EKey = "a-test-only-signing-key-of-32-chars-or-more";
    private const string Route = "/api/v1/admin/e2e/purge";

    private readonly DatabaseFixture _database = database;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Purge_removes_e2e_records_and_keeps_real_data_intact()
    {
        AddUser("real-painter-1", "real@example.com", "Real Painter");
        AddUser("e2e-seeder", "e2e@example.test", "E2E Seeder");
        AddUser("painter-run-1", "painter@example.test", "E2E Painter");
        AddUser("other-run-1", "other@example.test", "E2E Other");

        var realPaintId = UpsertPaint(BrandId("vallejo"), "Bloody Red", (154, 17, 21), code: "70.951", category: "Game Color");
        var e2ePaintId = UpsertPaint(BrandId("vallejo"), "Shiny Skin r1", (224, 180, 154), code: "E2E-r1-0", category: "E2E r1");
        var bottlesPaintId = UpsertPaint(BrandId("vallejo"), "Bottles Paint r1", (10, 20, 30), code: "BP-1", category: "Model Color");

        await using var api = ApiFactory.Create(
            _database.AppConnectionString,
            settings: new Dictionary<string, string> { [AuthSetup.E2EKeySetting] = E2EKey });
        using var admin = api.CreateClient().SignInAs("e2e-cleanup", AuthPolicies.AdminRole);
        using var e2ePainter = api.CreateClient().SignInAs("painter-run-1");
        using var realPainter = api.CreateClient().SignInAs("real-painter-1");

        using var createdBrand = await admin.PostAsJsonAsync("/api/v1/admin/brands", new { name = "E2E Brand r1" }, Ct);
        Assert.Equal(HttpStatusCode.Created, createdBrand.StatusCode);

        await e2ePainter.PutAsync($"/api/v1/users/me/favorite-paints/{realPaintId}", null, Ct);
        await e2ePainter.PutAsync($"/api/v1/users/me/inventory/{e2ePaintId}", null, Ct);
        await realPainter.PutAsync($"/api/v1/users/me/favorite-paints/{realPaintId}", null, Ct);
        await realPainter.PutAsync($"/api/v1/users/me/favorite-paints/{bottlesPaintId}", null, Ct);

        using var createdRecipe = await e2ePainter.PostAsJsonAsync("/api/v1/recipes", new
        {
            name = "E2E Skin Mix",
            ingredients = new[] { new { paintId = e2ePaintId, ratio = 1m, order = 0 } },
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, createdRecipe.StatusCode);

        using var response = await admin.PostAsync(Route, null, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var purged = await response.Content.ReadFromJsonAsync<PurgeE2EDataResult>(Ct);
        Assert.NotNull(purged);
        Assert.Equal(4, purged.Users); // e2e-seeder, painter-run-1, other-run-1, e2e-cleanup
        Assert.Equal(1, purged.Brands);
        Assert.Equal(2, purged.Paints); // e2ePaintId + bottlesPaintId
        Assert.Equal(1, purged.Recipes);

        Assert.Equal(1, Count("Users WHERE Id = 'real-painter-1'"));
        Assert.Equal(0, Count("Users WHERE Id LIKE 'e2e-%' OR Id LIKE 'painter-%' OR Id LIKE 'other-%'"));
        Assert.Equal(0, Count("Brands WHERE Name LIKE 'E2E Brand %'"));
        Assert.Equal(1, Count($"Paints WHERE Id = {realPaintId}"));
        Assert.Equal(0, Count($"Paints WHERE Id IN ({e2ePaintId}, {bottlesPaintId})"));
        Assert.Equal(1, Count($"UserFavorites WHERE UserId = 'real-painter-1' AND PaintId = {realPaintId}"));
        Assert.Equal(0, Count("PaintRecipes"));
    }

    [Fact]
    public async Task Non_admin_and_anonymous_callers_are_rejected()
    {
        await using var api = ApiFactory.Create(
            _database.AppConnectionString,
            settings: new Dictionary<string, string> { [AuthSetup.E2EKeySetting] = E2EKey });
        using var anonymous = api.CreateClient();
        using var painter = api.CreateClient().SignInAs("painter-1");

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync(Route, null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await painter.PostAsync(Route, null, Ct)).StatusCode);
    }

    [Theory]
    [InlineData("Development", "")]
    [InlineData("Production", E2EKey)]
    public async Task Purge_returns_not_found_outside_development_or_without_e2e_key(string environment, string key)
    {
        AddUser("e2e-keep");
        await using var api = ApiFactory.Create(
            _database.AppConnectionString,
            environment: environment,
            settings: new Dictionary<string, string> { [AuthSetup.E2EKeySetting] = key });
        using var admin = api.CreateClient().SignInAs("real-admin", AuthPolicies.AdminRole);

        using var response = await admin.PostAsync(Route, null, Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(1, Count("Users WHERE Id = 'e2e-keep'"));
    }
}

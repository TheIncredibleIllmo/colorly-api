using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Colorly.Api.IntegrationTests.Api;

public sealed class OpenApiTests
{
    [Fact]
    public async Task Integers_are_integers_in_the_document()
    {
        // The web app's types are generated from this document: "integer or string" would make them number | string.
        await using var api = ApiFactory.Create();
        using var client = api.CreateClient();

        var document = await client.GetStringAsync("/openapi/v1.json", TestContext.Current.CancellationToken);
        using var json = JsonDocument.Parse(document);
        var id = json.RootElement.GetProperty("components").GetProperty("schemas").GetProperty("ExploreBrandDto")
            .GetProperty("properties").GetProperty("id");

        Assert.Equal("integer", id.GetProperty("type").GetString());
        Assert.DoesNotContain("\"string\"]", document.Replace(" ", ""));
    }

    [Fact]
    public async Task Document_describes_every_endpoint_with_its_real_path()
    {
        await using var api = ApiFactory.Create();
        using var client = api.CreateClient();

        using var document = JsonDocument.Parse(
            await client.GetStringAsync("/openapi/v1.json", TestContext.Current.CancellationToken));
        var paths = document.RootElement.GetProperty("paths");

        AssertOperation(paths, "/api/v1/brands", "ListBrands", ["200"]);
        AssertOperation(paths, "/api/v1/paints", "CreatePaint", ["201", "400", "401", "403", "409"], method: "post");
        AssertOperation(paths, "/api/v1/paints/{id}", "UpdatePaint", ["200", "400", "401", "403", "404", "409"], method: "put");
        AssertOperation(paths, "/api/v1/brands/{id}/categories", "ListBrandCategories", ["200", "400", "404"]);
        AssertOperation(paths, "/api/v1/feature-flags", "GetFeatureFlags", ["200"]);
        AssertOperation(paths, "/api/v1/paints", "SearchPaints", ["200", "400", "401"]);
        AssertOperation(paths, "/api/v1/explore/brands", "ListExploreBrands", ["200"]);
        AssertOperation(paths, "/api/v1/explore/brands/{id}", "GetExploreBrand", ["200", "400", "404"]);
        AssertOperation(paths, "/api/v1/paints/{id}", "GetPaintDetail", ["200", "400", "404"]);
        AssertOperation(paths, "/api/v1/admin/paints/imports", "StartCatalogImport", ["202", "400", "401", "403"], method: "post");
        AssertOperation(paths, "/api/v1/admin/paints/imports/{id}", "GetCatalogImport", ["200", "400", "401", "403", "404"]);
        AssertOperation(paths, "/api/v1/admin/actions", "ListAdminActions", ["200", "400", "401", "403"]);
        AssertOperation(paths, "/api/v1/users/me/favorite-paints", "ListFavoritePaints", ["200", "400", "401", "403"]);
        AssertOperation(paths, "/api/v1/users/me/favorite-paints/{paintId}", "FavoritePaint", ["204", "400", "401", "403", "404", "409"], method: "put");
        AssertOperation(paths, "/api/v1/users/me/favorite-paints/{paintId}", "UnfavoritePaint", ["204", "400", "401", "403"], method: "delete");
        AssertOperation(paths, "/api/v1/users/me/inventory", "ListInventory", ["200", "400", "401", "403"]);
        AssertOperation(paths, "/api/v1/users/me/inventory/{paintId}", "AddToInventory", ["204", "400", "401", "403", "404", "409"], method: "put");
        AssertOperation(paths, "/api/v1/users/me/inventory/{paintId}", "RemoveFromInventory", ["204", "400", "401", "403"], method: "delete");
        AssertOperation(paths, "/api/v1/recipes", "CreateRecipe", ["201", "400", "401", "403", "409"], method: "post");
        AssertOperation(paths, "/api/v1/recipes", "ListMyRecipes", ["200", "400", "401", "403"]);
        AssertOperation(paths, "/api/v1/recipes/{id}", "GetRecipe", ["200", "400", "401", "403", "404"]);
        AssertOperation(paths, "/api/v1/recipes/{id}", "UpdateRecipe", ["200", "400", "401", "403", "404"], method: "put");
        AssertOperation(paths, "/api/v1/recipes/{id}/convert", "ConvertRecipe", ["200", "400", "401", "403", "404", "503"]);
        AssertOperation(paths, "/api/v1/recipes/{id}", "DeleteRecipe", ["204", "400", "401", "403", "404"], method: "delete");
        AssertOperation(paths, "/api/v1/paints/lookup", "LookupPaint", ["200", "400", "401", "403", "404"]);
        AssertOperation(paths, "/api/v1/paints/match-color", "MatchColor", ["200", "400", "401", "403", "429"], method: "post");
        AssertOperation(paths, "/api/v1/paints/mix", "MixPaints", ["200", "400", "401", "403"], method: "post");
        AssertOperation(paths, "/api/v1/paints/identify", "IdentifyPaint", ["200", "400", "401", "403", "429", "503"], method: "post");
        AssertOperation(paths, "/api/v1/paints/{id}/harmonies", "GetPaintHarmonies", ["200", "400", "401", "404", "429"]);
        AssertOperation(paths, "/api/v1/paints/suggest-mixes", "SuggestMixes", ["200", "400", "401", "403", "429"], method: "post");
        AssertOperation(paths, "/api/v1/users/me/inventory/{paintId}/adjust", "AdjustInventory", ["200", "400", "401", "403", "404", "409"], method: "post");
        AssertOperation(paths, "/api/v1/users/me/inventory/{paintId}/low", "SetLowStock", ["204", "400", "401", "403", "404"], method: "put");
        AssertOperation(paths, "/api/v1/users/me/shopping-list", "GetShoppingList", ["200", "400", "401", "403"]);
        AssertOperation(paths, "/api/v1/users/me/shopping-list/{paintId}", "AddToShoppingList", ["204", "400", "401", "403", "404", "409"], method: "put");
        AssertOperation(paths, "/api/v1/users/me/shopping-list/{paintId}", "RemoveFromShoppingList", ["204", "400", "401", "403"], method: "delete");
        AssertOperation(paths, "/api/v1/users/me/shopping-list/{paintId}/bought", "BuyShoppingListItem", ["200", "400", "401", "403", "404", "409"], method: "post");
        AssertOperation(paths, "/api/v1/users/me/shopping-list/from-recipes", "AddRecipePaintsToShoppingList", ["200", "400", "401", "403", "404"], method: "post");
        AssertOperation(paths, "/api/v1/projects", "ListMyProjects", ["200", "400", "401", "403"]);
        AssertOperation(paths, "/api/v1/projects", "CreateProject", ["201", "400", "401", "403", "409"], method: "post");
        AssertOperation(paths, "/api/v1/projects/{id}", "GetProject", ["200", "400", "401", "403", "404"]);
        AssertOperation(paths, "/api/v1/projects/{id}", "UpdateProject", ["200", "400", "401", "403", "404"], method: "put");
        AssertOperation(paths, "/api/v1/projects/{id}", "DeleteProject", ["204", "400", "401", "403", "404"], method: "delete");
        AssertOperation(paths, "/api/v1/projects/{id}/photos", "AddProjectPhoto", ["201", "400", "401", "403", "404", "409", "429", "503"], method: "post");
        AssertOperation(paths, "/api/v1/projects/{id}/photos/{photoId}/{size}", "GetProjectPhoto", ["200", "400", "401", "403", "404"]);
        AssertOperation(paths, "/api/v1/projects/{id}/photos/{photoId}", "DeleteProjectPhoto", ["204", "400", "401", "403", "404"], method: "delete");
        AssertOperation(paths, "/api/v1/projects/{id}/photos/{photoId}/colors", "SaveProjectPhotoColors", ["200", "400", "401", "403", "404"], method: "put");
        AssertOperation(paths, "/api/v1/paints/match-colors", "MatchColors", ["200", "400", "401", "403", "429"], method: "post");
        AssertOperation(paths, "/health/live", "GetLiveness", ["200"]);
        AssertOperation(paths, "/health/ready", "GetReadiness", ["200", "503"]);
    }

    [Fact]
    public async Task Document_asks_for_sign_in_on_admin_operations_only()
    {
        await using var api = ApiFactory.Create();
        using var client = api.CreateClient();

        using var document = JsonDocument.Parse(
            await client.GetStringAsync("/openapi/v1.json", TestContext.Current.CancellationToken));
        var paths = document.RootElement.GetProperty("paths");

        Assert.True(paths.GetProperty("/api/v1/paints").GetProperty("post").TryGetProperty("security", out _));
        Assert.False(paths.GetProperty("/api/v1/paints").GetProperty("get").TryGetProperty("security", out _));
        Assert.Equal("oauth2", document.RootElement.GetProperty("components").GetProperty("securitySchemes")
            .GetProperty("entra").GetProperty("type").GetString());
    }

    [Fact]
    public async Task Scalar_serves_its_page_and_every_script_the_page_loads()
    {
        await using var api = ApiFactory.Create();
        using var client = api.CreateClient();
        var ct = TestContext.Current.CancellationToken;

        using var page = await client.GetAsync("/scalar/", ct);
        var html = await page.Content.ReadAsStringAsync(ct);

        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("openapi/v1.json", html);
        var scripts = Regex.Matches(html, "<script[^>]+src=\"([^\"]+)\"").Select(match => match.Groups[1].Value).ToList();
        Assert.NotEmpty(scripts);
        foreach (var script in scripts)
        {
            using var asset = await client.GetAsync(new Uri(page.RequestMessage!.RequestUri!, script), ct);
            Assert.Equal(HttpStatusCode.OK, asset.StatusCode);
        }
    }

    [Theory]
    [InlineData("/openapi/v1.json")]
    [InlineData("/scalar/")]
    public async Task Documentation_is_not_exposed_in_production(string path)
    {
        await using var api = ApiFactory.Create(environment: "Production");
        using var client = api.CreateClient();

        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static void AssertOperation(JsonElement paths, string path, string operationId, string[] statusCodes, string method = "get")
    {
        var operation = paths.GetProperty(path).GetProperty(method);

        Assert.Equal(operationId, operation.GetProperty("operationId").GetString());
        Assert.Equal(statusCodes, operation.GetProperty("responses").EnumerateObject().Select(response => response.Name).Order());
    }
}

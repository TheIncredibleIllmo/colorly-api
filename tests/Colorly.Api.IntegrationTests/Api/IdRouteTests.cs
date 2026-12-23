using System.Net;
using System.Net.Http.Json;
using Colorly.Api.IntegrationTests.Database;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Colorly.Api.IntegrationTests.Api;

/// <summary>A zero or negative id in a route is a bad request, not a missing thing.</summary>
public sealed class IdRouteTests(DatabaseFixture database) : DatabaseTest(database)
{
    private readonly DatabaseFixture _database = database;
    private WebApplicationFactory<Program> _api = null!;
    private HttpClient _admin = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _api = ApiFactory.Create(_database.AppConnectionString, "Production");
        _admin = _api.CreateClient().SignInAsAdmin();
    }

    public override async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _api.DisposeAsync();
        await base.DisposeAsync();
    }

    [Theory]
    [InlineData("GET", "/api/v1/paints/{0}", "id")]
    [InlineData("GET", "/api/v1/brands/{0}/categories", "id")]
    [InlineData("GET", "/api/v1/explore/brands/{0}", "id")]
    [InlineData("PUT", "/api/v1/users/me/favorite-paints/{0}", "paintId")]
    [InlineData("DELETE", "/api/v1/users/me/favorite-paints/{0}", "paintId")]
    [InlineData("PUT", "/api/v1/users/me/inventory/{0}", "paintId")]
    [InlineData("DELETE", "/api/v1/users/me/inventory/{0}", "paintId")]
    [InlineData("POST", "/api/v1/users/me/inventory/{0}/adjust?delta=1", "paintId")]
    [InlineData("PUT", "/api/v1/users/me/inventory/{0}/low?isLow=true", "paintId")]
    [InlineData("PUT", "/api/v1/users/me/shopping-list/{0}", "paintId")]
    [InlineData("DELETE", "/api/v1/users/me/shopping-list/{0}", "paintId")]
    [InlineData("POST", "/api/v1/users/me/shopping-list/{0}/bought", "paintId")]
    [InlineData("GET", "/api/v1/paints/{0}/harmonies", "id")]
    [InlineData("GET", "/api/v1/projects/{0}", "id")]
    [InlineData("DELETE", "/api/v1/projects/{0}", "id")]
    [InlineData("GET", "/api/v1/recipes/{0}", "id")]
    [InlineData("DELETE", "/api/v1/recipes/{0}", "id")]
    [InlineData("GET", "/api/v1/recipes/{0}/convert?targetBrandId=1", "id")]
    [InlineData("GET", "/api/v1/admin/paints/imports/{0}", "id")]
    public async Task A_zero_or_negative_id_is_400(string method, string route, string key)
    {
        foreach (var id in new[] { 0, -1 })
        {
            using var request = new HttpRequestMessage(new HttpMethod(method), string.Format(route, id));
            using var response = await _admin.SendAsync(request, Ct);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var problem = await response.Content.ReadFromJsonAsync<ValidationProblem>(Ct);
            Assert.Contains(key, problem!.Errors.Keys);
        }
    }

    [Fact]
    public async Task An_id_that_is_positive_but_unknown_is_still_404()
    {
        using var paint = await _admin.GetAsync("/api/v1/paints/999999", Ct);
        using var recipe = await _admin.GetAsync("/api/v1/recipes/999999", Ct);

        Assert.Equal([HttpStatusCode.NotFound, HttpStatusCode.NotFound], [paint.StatusCode, recipe.StatusCode]);
    }

    private sealed record ValidationProblem(Dictionary<string, string[]> Errors);
}

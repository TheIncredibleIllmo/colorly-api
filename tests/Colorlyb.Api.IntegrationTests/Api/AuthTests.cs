using System.Net;
using Colorlyb.Api.IntegrationTests.Database;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Colorlyb.Api.IntegrationTests.Api;

public sealed class AuthTests(DatabaseFixture database) : DatabaseTest(database)
{
    private const string AdminRoute = "/api/v1/admin/paints/imports/999999";
    private const string PublicRoute = "/api/v1/brands";

    private readonly DatabaseFixture _database = database;
    private WebApplicationFactory<Program> _api = null!;
    private HttpClient _client = null!;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _api = ApiFactory.Create(_database.AppConnectionString, "Production");
        _client = _api.CreateClient();
    }

    private async Task<HttpStatusCode> GetAsync(string path)
    {
        using var response = await _client.GetAsync(path, TestContext.Current.CancellationToken);
        return response.StatusCode;
    }

    [Fact]
    public async Task Admin_route_without_a_token_is_unauthorized() =>
        Assert.Equal(HttpStatusCode.Unauthorized, await GetAsync(AdminRoute));

    [Theory]
    [InlineData(null, "access_as_user", HttpStatusCode.Forbidden)] // a Painter
    [InlineData("Painter", "access_as_user", HttpStatusCode.Forbidden)]
    [InlineData("Admin", null, HttpStatusCode.Forbidden)] // a service's own token
    [InlineData("Admin", "something_else", HttpStatusCode.Forbidden)]
    [InlineData("Admin", "access_as_user", HttpStatusCode.NotFound)] // let through; the import doesn't exist
    public async Task Admin_route_needs_a_signed_in_admin(string? role, string? scope, HttpStatusCode expected)
    {
        _client.SignInAs("someone", role, scope);

        Assert.Equal(expected, await GetAsync(AdminRoute));
    }

    [Fact]
    public async Task First_request_creates_the_user_and_later_ones_refresh_the_email()
    {
        _client.SignInAs("new-user", email: "first@example.com");
        await GetAsync(PublicRoute);
        _client.SignInAs("new-user", email: "second@example.com");
        await GetAsync(PublicRoute);

        Assert.Equal(1, Count("Users WHERE Id = 'new-user' AND Email = 'second@example.com'"));
    }

    [Fact]
    public async Task A_suspended_user_is_rejected_even_on_a_public_route()
    {
        _client.SignInAs("suspended", "Admin");
        Assert.Equal(HttpStatusCode.OK, await GetAsync(PublicRoute));

        Execute("sp_SuspendUser", new { UserId = "suspended", SuspendedBy = "suspended" });

        Assert.Equal(HttpStatusCode.Forbidden, await GetAsync(PublicRoute));
        Assert.Equal(HttpStatusCode.Forbidden, await GetAsync(AdminRoute));
    }

    [Fact]
    public async Task Without_tenant_settings_the_api_runs_and_accepts_no_token()
    {
        // The real setup, not the test scheme: what a fresh clone gets before user secrets are set.
        await using var api = new WebApplicationFactory<Program>().WithWebHostBuilder(host => host
            .UseEnvironment("Development")
            .UseSetting("ConnectionStrings:ColorlybDb", _database.AppConnectionString)
            .UseSetting("ConnectionStrings:servicebus", ApiFactory.UnreachableServiceBus)
            .UseSetting("Entra:ClientId", ""));
        using var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", "not-a-token");
        var ct = TestContext.Current.CancellationToken;

        using var open = await client.GetAsync(PublicRoute, ct);
        using var admin = await client.GetAsync(AdminRoute, ct);
        using var document = await client.GetAsync("/openapi/v1.json", ct);

        Assert.Equal(HttpStatusCode.OK, open.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, admin.StatusCode);
        Assert.Equal(HttpStatusCode.OK, document.StatusCode);
    }

    [Fact]
    public async Task An_anonymous_request_creates_no_user()
    {
        var before = Count("Users");

        Assert.Equal(HttpStatusCode.OK, await GetAsync(PublicRoute));
        Assert.Equal(before, Count("Users"));
    }
}

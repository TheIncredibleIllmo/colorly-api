using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Colorlyb.Api.Common.Identity;
using Colorlyb.Api.IntegrationTests.Database;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.Tokens;

namespace Colorlyb.Api.IntegrationTests.Api;

/// <summary>The sign-in the browser tests use: a token signed with a shared key, accepted in Development only. No fake handler here: the real bearer setup runs.</summary>
public sealed class E2ESignInTests(DatabaseFixture database) : DatabaseTest(database)
{
    private const string Key = "a-test-only-signing-key-of-32-chars-or-more";
    private const string UserRoute = "/api/v1/users/me/inventory";
    private const string AdminRoute = "/api/v1/admin/paints/imports/999999";

    private readonly DatabaseFixture _database = database;

    private HttpClient Client(string environment, string? key = Key)
    {
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(host => host
            .UseEnvironment(environment)
            .UseSetting("ConnectionStrings:ColorlybDb", _database.AppConnectionString)
            .UseSetting("ConnectionStrings:servicebus", ApiFactory.UnreachableServiceBus)
            .UseSetting("Meilisearch:Url", "")
            .UseSetting("Meilisearch:BootstrapOnStart", "false")
            .UseSetting("DocumentIntelligence:Endpoint", "")
            .UseSetting("Entra:Instance", "https://test.ciamlogin.com/")
            .UseSetting("Entra:TenantId", "00000000-0000-0000-0000-000000000001")
            .UseSetting("Entra:ClientId", "00000000-0000-0000-0000-000000000002")
            .UseSetting("Entra:Scope", "api://colorly-api/access_as_user")
            .UseSetting(AuthSetup.E2EKeySetting, key ?? ""));
        return factory.CreateClient();
    }

    private static string Token(string signingKey = Key, string? role = null, string issuer = AuthSetup.E2EIssuer)
    {
        var claims = new List<Claim> { new(Claims.ObjectId, "e2e-user"), new(Claims.Scopes, AuthPolicies.UserScope), new(Claims.Name, "E2E User") };
        if (role is not null) claims.Add(new(Claims.Roles, role));
        var credentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)), SecurityAlgorithms.HmacSha256);
        return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(issuer, null, claims, expires: DateTime.UtcNow.AddHours(1), signingCredentials: credentials));
    }

    private static async Task<HttpStatusCode> GetAsync(HttpClient client, string path, string? token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        return response.StatusCode;
    }

    [Fact]
    public async Task A_token_signed_with_the_test_key_signs_a_user_in_and_the_admin_role_opens_admin_routes()
    {
        using var client = Client("Development");

        Assert.Equal(HttpStatusCode.OK, await GetAsync(client, UserRoute, Token()));
        Assert.Equal(HttpStatusCode.Forbidden, await GetAsync(client, AdminRoute, Token()));
        Assert.Equal(HttpStatusCode.NotFound, await GetAsync(client, AdminRoute, Token(role: "Admin")));
    }

    [Fact]
    public async Task A_token_with_another_key_or_issuer_or_none_is_refused()
    {
        using var client = Client("Development");

        Assert.Equal(HttpStatusCode.Unauthorized, await GetAsync(client, UserRoute, Token("another-key-that-is-also-32-chars-long!")));
        Assert.Equal(HttpStatusCode.Unauthorized, await GetAsync(client, UserRoute, Token(issuer: "someone-else")));
        Assert.Equal(HttpStatusCode.Unauthorized, await GetAsync(client, UserRoute, null));
    }

    [Fact]
    public async Task Outside_Development_the_test_key_is_ignored()
    {
        using var client = Client("Production");

        Assert.Equal(HttpStatusCode.Unauthorized, await GetAsync(client, UserRoute, Token()));
    }

    [Fact]
    public void A_short_key_stops_the_API_from_starting()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Client("Development", "too-short"));

        Assert.Contains("at least 32", error.Message);
    }
}

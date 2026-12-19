using System.Security.Claims;
using System.Text.Encodings.Web;
using Colorlyb.Api.Common.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Colorlyb.Api.IntegrationTests.Api;

/// <summary>
/// Stands in for Entra in tests only: the request headers become the claims a real token would carry.
/// The application never registers this.
/// </summary>
internal sealed class TestAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Test";
    public const string UserHeader = "X-Test-User";
    public const string RoleHeader = "X-Test-Role";
    public const string ScopeHeader = "X-Test-Scope";
    public const string EmailHeader = "X-Test-Email";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(UserHeader, out var user))
            return Task.FromResult(AuthenticateResult.NoResult());

        var claims = new List<Claim> { new(Claims.ObjectId, user.ToString()) };
        Add(claims, Claims.Roles, RoleHeader);
        Add(claims, Claims.Scopes, ScopeHeader);
        Add(claims, Claims.Email, EmailHeader);

        var identity = new ClaimsIdentity(claims, SchemeName, Claims.Name, Claims.Roles);
        return Task.FromResult(AuthenticateResult.Success(new(new ClaimsPrincipal(identity), SchemeName)));
    }

    private void Add(List<Claim> claims, string type, string header)
    {
        if (Request.Headers.TryGetValue(header, out var value))
            claims.Add(new(type, value.ToString()));
    }
}

internal static class TestSignIn
{
    public const string AdminId = "test-admin";

    public static HttpClient SignInAs(
        this HttpClient client, string userId, string? role = null, string? scope = AuthPolicies.UserScope, string? email = null)
    {
        Set(TestAuthHandler.UserHeader, userId);
        Set(TestAuthHandler.RoleHeader, role);
        Set(TestAuthHandler.ScopeHeader, scope);
        Set(TestAuthHandler.EmailHeader, email);
        return client;

        void Set(string header, string? value)
        {
            client.DefaultRequestHeaders.Remove(header);
            if (value is not null)
                client.DefaultRequestHeaders.Add(header, value);
        }
    }

    public static HttpClient SignInAsAdmin(this HttpClient client) => client.SignInAs(AdminId, AuthPolicies.AdminRole);
}

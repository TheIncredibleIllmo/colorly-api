using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Identity.Web;
using Microsoft.IdentityModel.Tokens;

namespace Colorlyb.Api.Common.Identity;

/// <summary>Claim names as Entra sends them; see docs/auth/authentication-strategy.md.</summary>
public static class Claims
{
    public const string ObjectId = "oid";
    public const string Email = "email";
    public const string Name = "name";
    public const string Roles = "roles";
    public const string Scopes = "scp";
}

public static class AuthPolicies
{
    public const string Admin = "Admin";
    public const string AdminRole = "Admin";
    public const string UserScope = "access_as_user";

    /// <summary>A person signed in through one of this app's clients, not a service's own token.</summary>
    public static bool IsSignedInUser(this ClaimsPrincipal user) =>
        user.HasClaim(claim => claim.Type == Claims.ObjectId)
        && user.FindAll(Claims.Scopes).Any(claim => claim.Value.Split(' ').Contains(UserScope));

    public static string UserId(this ClaimsPrincipal user) =>
        user.FindFirstValue(Claims.ObjectId) ?? throw new InvalidOperationException("The token has no 'oid' claim.");
}

public static class AuthSetup
{
    /// <summary>Whether the tenant settings are present. They are not committed; see README.md.</summary>
    public static bool HasEntraSettings(this IConfiguration configuration) =>
        new[] { "Instance", "TenantId", "ClientId", "Scope" }.All(key => !string.IsNullOrEmpty(configuration[$"Entra:{key}"]));

    /// <summary>The issuer of the tokens the end-to-end tests sign themselves; see <see cref="E2EKeySetting"/>.</summary>
    public const string E2EIssuer = "colorlyb-e2e";

    /// <summary>The shared key that turns on test sign-in. Only read in Development; the web app's tests sign with the same key.</summary>
    public const string E2EKeySetting = "E2E:SigningKey";

    private const int E2EMinKeyLength = 32;

    /// <summary>
    /// Whether this run accepts tokens signed with the end-to-end test key instead of Entra tokens. Development only,
    /// and only when the key is set (an environment variable or User Secrets; never committed), so a real deployment
    /// cannot turn it on.
    /// </summary>
    public static bool UsesE2ESignIn(this WebApplicationBuilder builder) =>
        builder.Environment.IsDevelopment() && !string.IsNullOrEmpty(builder.Configuration[E2EKeySetting]);

    public static void AddColorlybAuthentication(this WebApplicationBuilder builder)
    {
        var authentication = builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme);
        if (builder.UsesE2ESignIn())
        {
            var key = builder.Configuration[E2EKeySetting]!;
            if (key.Length < E2EMinKeyLength)
                throw new InvalidOperationException($"{E2EKeySetting} must be at least {E2EMinKeyLength} characters.");
            authentication.AddJwtBearer(options => options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = E2EIssuer,
                ValidateAudience = false,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
            });
        }
        // A fresh clone has no tenant settings. The catalog still works there, and no token is accepted.
        else if (builder.Environment.IsDevelopment() && !builder.Configuration.HasEntraSettings())
            authentication.AddJwtBearer();
        else
            authentication.AddMicrosoftIdentityWebApi(builder.Configuration.GetSection("Entra"));

        // Keep the token's own claim names instead of the long WS-* ones.
        builder.Services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
        {
            options.MapInboundClaims = false;
            options.TokenValidationParameters.NameClaimType = Claims.Name;
            options.TokenValidationParameters.RoleClaimType = Claims.Roles;
        });

        // No role means Painter, so "signed in" is the only check a Painter route needs.
        var signedIn = new AuthorizationPolicyBuilder()
            .RequireAssertion(context => context.User.IsSignedInUser())
            .RequireAuthenticatedUser()
            .Build();
        builder.Services.AddAuthorizationBuilder()
            .SetDefaultPolicy(signedIn)
            .AddPolicy(AuthPolicies.Admin, policy => policy.Combine(signedIn).RequireRole(AuthPolicies.AdminRole));
    }
}

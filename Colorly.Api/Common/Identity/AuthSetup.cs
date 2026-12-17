using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Identity.Web;

namespace Colorly.Api.Common.Identity;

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

    public static void AddColorlyAuthentication(this WebApplicationBuilder builder)
    {
        var authentication = builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme);
        // A fresh clone has no tenant settings. The catalog still works there, and no token is accepted.
        if (builder.Environment.IsDevelopment() && !builder.Configuration.HasEntraSettings())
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

using System.Security.Claims;
using System.Text;
using Colorly.Api.Common.Hosting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Identity.Web;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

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

    /// <summary>For a route open to everyone that shows a signed-in caller their own marks.</summary>
    public static string? UserIdOrNull(this ClaimsPrincipal user) => user.IsSignedInUser() ? user.UserId() : null;

    public static string UserId(this ClaimsPrincipal user) =>
        user.FindFirstValue(Claims.ObjectId) ?? throw new InvalidOperationException("The token has no 'oid' claim.");
}

public static class AuthSetup
{
    /// <summary>Whether the tenant settings are present. They are not committed; see README.md.</summary>
    public static bool HasEntraSettings(this IConfiguration configuration) =>
        new[] { "Instance", "TenantId", "ClientId", "Scope" }.All(key => !string.IsNullOrEmpty(configuration[$"Entra:{key}"]));

    /// <summary>The issuer of the tokens the end-to-end tests sign themselves; see <see cref="E2EKeySetting"/>.</summary>
    public const string E2EIssuer = "colorly-e2e";

    /// <summary>The shared key that turns on test sign-in. Only read in Development; the web app's tests sign with the same key.</summary>
    public const string E2EKeySetting = "E2E:SigningKey";

    public const string E2EScheme = "E2E";
    private const string DualScheme = "EntraOrE2E";
    private const int E2EMinKeyLength = 32;
    private static readonly JsonWebTokenHandler TokenReader = new();

    /// <summary>
    /// Whether this run accepts tokens signed with the end-to-end test key (in addition to Entra when configured).
    /// Development only, and only when the key is set (an environment variable, Key Vault, or User Secrets; never
    /// committed). On Azure the key stops the API from starting: whoever holds it can sign in as anyone, Admin included.
    /// </summary>
    public static bool UsesE2ESignIn(this WebApplicationBuilder builder)
    {
        if (string.IsNullOrEmpty(builder.Configuration[E2EKeySetting]))
            return false;
        if (builder.Configuration.IsHostedInAzure())
            throw new InvalidOperationException($"{E2EKeySetting} is set on an Azure host. The test sign-in is for a laptop or a build agent only: remove the setting.");
        return builder.Environment.IsDevelopment();
    }

    /// <summary>
    /// Peeks at the unvalidated JWT issuer so a dual-mode Development host (real Entra web app + E2E web app sharing one
    /// API) routes test tokens to the symmetric-key handler and everything else to Entra. Signature validation still runs
    /// in the chosen handler.
    /// </summary>
    public static bool IsE2EToken(string? authorizationHeader)
    {
        if (string.IsNullOrWhiteSpace(authorizationHeader)
            || !authorizationHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return false;

        var raw = authorizationHeader["Bearer ".Length..].Trim();
        return TokenReader.CanReadToken(raw)
            && string.Equals(TokenReader.ReadJsonWebToken(raw).Issuer, E2EIssuer, StringComparison.Ordinal);
    }

    public static void AddColorlyAuthentication(this WebApplicationBuilder builder)
    {
        var useE2E = builder.UsesE2ESignIn();
        var hasEntra = builder.Configuration.HasEntraSettings();

        if (useE2E && hasEntra)
        {
            var key = ValidateE2EKey(builder.Configuration[E2EKeySetting]!);
            var authentication = builder.Services.AddAuthentication(DualScheme);
            authentication.AddPolicyScheme(DualScheme, DualScheme, options =>
                options.ForwardDefaultSelector = context =>
                    IsE2EToken(context.Request.Headers.Authorization)
                        ? E2EScheme
                        : JwtBearerDefaults.AuthenticationScheme);
            authentication.AddMicrosoftIdentityWebApi(builder.Configuration.GetSection("Entra"), jwtBearerScheme: JwtBearerDefaults.AuthenticationScheme);
            authentication.AddJwtBearer(E2EScheme, options => ConfigureE2EBearer(options, key));
        }
        else if (useE2E)
        {
            var key = ValidateE2EKey(builder.Configuration[E2EKeySetting]!);
            builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer(options => ConfigureE2EBearer(options, key));
        }
        // A fresh clone has no tenant settings. The catalog still works there, and no token is accepted.
        else if (builder.Environment.IsDevelopment() && !hasEntra)
        {
            builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        }
        else
        {
            builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddMicrosoftIdentityWebApi(builder.Configuration.GetSection("Entra"));
        }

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

    private static string ValidateE2EKey(string key) =>
        key.Length >= E2EMinKeyLength
            ? key
            : throw new InvalidOperationException($"{E2EKeySetting} must be at least {E2EMinKeyLength} characters.");

    private static void ConfigureE2EBearer(JwtBearerOptions options, string key)
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = E2EIssuer,
            ValidateAudience = false,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
            NameClaimType = Claims.Name,
            RoleClaimType = Claims.Roles,
        };
    }
}

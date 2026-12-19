using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using Scalar.AspNetCore;

namespace Colorlyb.Api.Common.Identity;

/// <summary>Lets a developer sign in from Scalar, which is mapped in Development only.</summary>
public static class ApiDocsSignIn
{
    private const string Scheme = "entra";

    public static void AddSignIn(this OpenApiOptions options, IConfiguration configuration)
    {
        if (!configuration.HasEntraSettings())
            return; // nothing to sign in to

        options.AddDocumentTransformer((document, _, _) =>
        {
            var authority = $"{configuration["Entra:Instance"]!.TrimEnd('/')}/{configuration["Entra:TenantId"]}/oauth2/v2.0";
            document.Components ??= new OpenApiComponents();
            document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
            document.Components.SecuritySchemes[Scheme] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.OAuth2,
                Flows = new OpenApiOAuthFlows
                {
                    AuthorizationCode = new OpenApiOAuthFlow
                    {
                        AuthorizationUrl = new Uri($"{authority}/authorize"),
                        TokenUrl = new Uri($"{authority}/token"),
                        Scopes = Scopes(configuration).ToDictionary(scope => scope, scope => scope),
                    },
                },
            };
            return Task.CompletedTask;
        });

        options.AddOperationTransformer((operation, context, _) =>
        {
            if (context.Description.ActionDescriptor.EndpointMetadata.OfType<IAuthorizeData>().Any())
            {
                operation.Security ??= [];
                operation.Security.Add(new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference(Scheme, context.Document)] = [configuration["Entra:Scope"]!],
                });
            }
            return Task.CompletedTask;
        });
    }

    public static void AddSignIn(this ScalarOptions options, IConfiguration configuration)
    {
        if (!configuration.HasEntraSettings())
            return;

        options.AddPreferredSecuritySchemes([Scheme])
            .AddAuthorizationCodeFlow(Scheme, flow =>
            {
                flow.ClientId = configuration["Entra:DocsClientId"];
                flow.RedirectUri = configuration["Entra:DocsRedirectUri"];
                flow.Pkce = Pkce.Sha256;
                flow.SelectedScopes = Scopes(configuration);
            });
    }

    // offline_access lets Scalar renew the 15-minute access token.
    private static string[] Scopes(IConfiguration configuration) =>
        ["openid", "profile", "offline_access", configuration["Entra:Scope"]!];
}

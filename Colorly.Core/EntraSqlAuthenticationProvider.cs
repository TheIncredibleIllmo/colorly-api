using Azure.Core;
using Azure.Identity;
using Microsoft.Data.SqlClient;

namespace Colorly.Core;

/// <summary>
/// Supplies Microsoft Entra access tokens for Microsoft.Data.SqlClient 8.x when a connection string uses
/// <c>Authentication=Active Directory Default</c> or <c>Active Directory Managed Identity</c>. Registered once at
/// startup by both the API and Functions so every <see cref="SqlConnection"/> (including health checks) uses Managed
/// Identity in Azure and developer credentials locally.
/// </summary>
public sealed class EntraSqlAuthenticationProvider(TokenCredential? credential = null) : SqlAuthenticationProvider
{
    private const string DefaultScopeSuffix = "/.default";
    private readonly TokenCredential _credential = credential ?? new DefaultAzureCredential();

    public override bool IsSupported(SqlAuthenticationMethod authenticationMethod) =>
        authenticationMethod is SqlAuthenticationMethod.ActiveDirectoryDefault
            or SqlAuthenticationMethod.ActiveDirectoryManagedIdentity;

    public override async Task<SqlAuthenticationToken> AcquireTokenAsync(SqlAuthenticationParameters parameters)
    {
        var scope = parameters.Resource.EndsWith(DefaultScopeSuffix, StringComparison.Ordinal)
            ? parameters.Resource
            : $"{parameters.Resource.TrimEnd('/')}{DefaultScopeSuffix}";
        var token = await _credential.GetTokenAsync(new TokenRequestContext([scope]), CancellationToken.None);
        return new SqlAuthenticationToken(token.Token, token.ExpiresOn);
    }

    public static void Register(TokenCredential? credential = null)
    {
        var provider = new EntraSqlAuthenticationProvider(credential);
        SetProvider(SqlAuthenticationMethod.ActiveDirectoryDefault, provider);
        SetProvider(SqlAuthenticationMethod.ActiveDirectoryManagedIdentity, provider);
    }
}

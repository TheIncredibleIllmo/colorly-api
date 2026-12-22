using Azure.Core;
using Colorly.Core;
using Microsoft.Data.SqlClient;

namespace Colorly.Api.Tests.Core;

public sealed class EntraSqlAuthenticationProviderTests
{
    [Theory]
    [InlineData(SqlAuthenticationMethod.ActiveDirectoryDefault, true)]
    [InlineData(SqlAuthenticationMethod.ActiveDirectoryManagedIdentity, true)]
    [InlineData(SqlAuthenticationMethod.SqlPassword, false)]
    public void Supports_only_entra_default_and_managed_identity_methods(SqlAuthenticationMethod method, bool expected)
    {
        var provider = new EntraSqlAuthenticationProvider(new StubCredential("tok", DateTimeOffset.UtcNow));

        Assert.Equal(expected, provider.IsSupported(method));
    }

    [Theory]
    [InlineData("https://database.windows.net", "https://database.windows.net/.default")]
    [InlineData("https://database.windows.net/", "https://database.windows.net/.default")]
    [InlineData("https://database.windows.net/.default", "https://database.windows.net/.default")]
    public async Task Acquires_token_with_default_scope(string resource, string expectedScope)
    {
        var expires = new DateTimeOffset(2026, 12, 22, 21, 0, 0, TimeSpan.Zero);
        var credential = new StubCredential("jwt-value", expires);
        var provider = new EntraSqlAuthenticationProvider(credential);
        var parameters = new SqlAuthenticationParameters(
            SqlAuthenticationMethod.ActiveDirectoryDefault, "sql.database.windows.net", "ColorlyDb",
            resource, "https://login.microsoftonline.com/common", "", "", Guid.NewGuid(), 15);

        var token = await provider.AcquireTokenAsync(parameters);

        Assert.Equal("jwt-value", token.AccessToken);
        Assert.Equal(expires, token.ExpiresOn);
        Assert.Equal([expectedScope], credential.LastScopes);
    }

    private sealed class StubCredential(string token, DateTimeOffset expiresOn) : TokenCredential
    {
        public string[] LastScopes { get; private set; } = [];

        public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken)
        {
            LastScopes = requestContext.Scopes;
            return new AccessToken(token, expiresOn);
        }

        public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            ValueTask.FromResult(GetToken(requestContext, cancellationToken));
    }
}

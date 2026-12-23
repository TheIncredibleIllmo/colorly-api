using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Colorly.Api.Common.Hosting;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.Messaging;
using Colorly.Api.Common.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace Colorly.Api.Tests.Common;

public sealed class ManagedIdentitySetupTests
{
    private const string TestKey = "a-test-only-signing-key-of-32-chars-or-more";

    [Theory]
    [InlineData("UseDevelopmentStorage=true", true)]
    [InlineData("DefaultEndpointsProtocol=https;AccountName=test;AccountKey=abc==", true)]
    [InlineData("https://stcolorlymediadev001.blob.core.windows.net/", false)]
    public void BlobStorage_distinguishes_connection_strings_from_service_uris(string value, bool expected) =>
        Assert.Equal(expected, BlobStorage.IsConnectionString(value));

    [Fact]
    public void BlobStorage_creates_client_from_endpoint_uri_in_connection_string()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:avatars"] = "https://stcolorlymediadev001.blob.core.windows.net/",
            })
            .Build();

        var client = BlobStorage.CreateClient(config);

        Assert.NotNull(client);
        Assert.Equal("stcolorlymediadev001.blob.core.windows.net", client.Uri.Host);
    }

    [Fact]
    public void BlobStorage_returns_null_when_unconfigured()
    {
        var config = new ConfigurationBuilder().Build();

        Assert.Null(BlobStorage.CreateClient(config));
    }

    [Theory]
    [InlineData("Endpoint=sb://localhost/;SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=SAS_KEY_VALUE;UseDevelopmentEmulator=true;", true)]
    [InlineData("sbns-colorly-dev-mxc-001.servicebus.windows.net", false)]
    public void ServiceBusConnection_distinguishes_connection_strings_from_namespaces(string value, bool expected) =>
        Assert.Equal(expected, ServiceBusConnection.IsConnectionString(value));

    [Fact]
    public async Task ServiceBusConnection_creates_client_for_managed_identity_namespace()
    {
        await using var client = ServiceBusConnection.CreateClient("sbns-colorly-dev-mxc-001.servicebus.windows.net");

        Assert.Equal("sbns-colorly-dev-mxc-001.servicebus.windows.net", client.FullyQualifiedNamespace);
    }

    [Theory]
    [InlineData(null, null, false)]
    [InlineData("http://localhost:8081/msi/token", null, true)]
    [InlineData(null, "app-colorly-api-dev-mxc-001", true)]
    public void Azure_hosting_is_read_from_what_App_Service_sets(string? identityEndpoint, string? siteName, bool expected)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["IDENTITY_ENDPOINT"] = identityEndpoint,
                ["WEBSITE_SITE_NAME"] = siteName,
            })
            .Build();

        Assert.Equal(expected, configuration.IsHostedInAzure());
    }

    [Fact]
    public void AuthSetup_recognizes_e2e_issuer_tokens_only()
    {
        Assert.False(AuthSetup.IsE2EToken(null));
        Assert.False(AuthSetup.IsE2EToken(""));
        Assert.False(AuthSetup.IsE2EToken("Basic abc"));
        Assert.False(AuthSetup.IsE2EToken("Bearer not-a-jwt"));
        Assert.True(AuthSetup.IsE2EToken($"Bearer {MintToken(AuthSetup.E2EIssuer)}"));
        Assert.False(AuthSetup.IsE2EToken($"Bearer {MintToken("https://example.ciamlogin.com/tenant/v2.0")}"));
    }

    private static string MintToken(string issuer)
    {
        var credentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(TestKey)), SecurityAlgorithms.HmacSha256);
        return new JwtSecurityTokenHandler().WriteToken(
            new JwtSecurityToken(issuer, null, [new Claim(Claims.ObjectId, "u1")], expires: DateTime.UtcNow.AddMinutes(5), signingCredentials: credentials));
    }
}

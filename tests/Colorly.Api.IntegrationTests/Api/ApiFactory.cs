using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Colorly.Api.IntegrationTests.Api;

/// <summary>The real API, pointed at the given database and Service Bus, with sign-in faked by TestAuthHandler.</summary>
internal static class ApiFactory
{
    // Port 1 refuses connections, which stands in for a database that is down.
    public const string Unreachable = "Server=localhost,1;User Id=sa;Password=unused;Connect Timeout=1;TrustServerCertificate=true";

    public const string UnreachableServiceBus =
        "Endpoint=sb://localhost:1;SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=unused;UseDevelopmentEmulator=true;";

    public static WebApplicationFactory<Program> Create(
        string connectionString = Unreachable, string environment = "Development", string serviceBus = UnreachableServiceBus,
        Action<IServiceCollection>? configureServices = null, IReadOnlyDictionary<string, string>? settings = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
        {
            // No search engine unless a test gives one, whatever a developer has in user secrets. Settings below win.
            host.UseSetting("Meilisearch:Url", "");
            host.UseSetting("Meilisearch:BootstrapOnStart", "false");
            // The pre-generated handlers, never compiled per host: each test starts a host, and on a CI agent compiling
            // in every one of them used most of its memory. A handler without generated code fails its test here.
            host.UseSetting("Wolverine:TypeLoadMode", "Static");
            foreach (var (key, value) in settings ?? new Dictionary<string, string>())
                host.UseSetting(key, value);

            host
            .UseEnvironment(environment)
            .UseSetting("ConnectionStrings:ColorlyDb", connectionString)
            .UseSetting("ConnectionStrings:servicebus", serviceBus)
            // Made-up tenant settings, so tests never depend on a developer's user secrets.
            .UseSetting("Entra:Instance", "https://test.ciamlogin.com/")
            .UseSetting("Entra:TenantId", "00000000-0000-0000-0000-000000000001")
            .UseSetting("Entra:ClientId", "00000000-0000-0000-0000-000000000002")
            .UseSetting("Entra:Scope", "api://colorly-api/access_as_user")
            .UseSetting("Entra:DocsClientId", "00000000-0000-0000-0000-000000000003")
            .UseSetting("Entra:DocsRedirectUri", "http://localhost/scalar/")
            // No text reader unless a test adds one, whatever a developer has in user secrets.
            .UseSetting("DocumentIntelligence:Endpoint", "")
            .ConfigureTestServices(services => services
                .AddAuthentication(TestAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { }))
            .ConfigureTestServices(services => configureServices?.Invoke(services));
        });
}

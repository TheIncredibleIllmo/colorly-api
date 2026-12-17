using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Colorly.Api.IntegrationTests.Api;

/// <summary>The real API, pointed at the given database and Service Bus.</summary>
internal static class ApiFactory
{
    // Port 1 refuses connections, which stands in for a database that is down.
    public const string Unreachable = "Server=localhost,1;User Id=sa;Password=unused;Connect Timeout=1;TrustServerCertificate=true";

    public const string UnreachableServiceBus =
        "Endpoint=sb://localhost:1;SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=unused;UseDevelopmentEmulator=true;";

    public static WebApplicationFactory<Program> Create(
        string connectionString = Unreachable, string environment = "Development", string serviceBus = UnreachableServiceBus) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(host => host
            .UseEnvironment(environment)
            .UseSetting("ConnectionStrings:ColorlyDb", connectionString)
            .UseSetting("ConnectionStrings:servicebus", serviceBus));
}

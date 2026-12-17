using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Colorly.Api.IntegrationTests.Api;

/// <summary>The real API, pointed at the given database.</summary>
internal static class ApiFactory
{
    // Port 1 refuses connections, which stands in for a database that is down.
    public const string Unreachable = "Server=localhost,1;User Id=sa;Password=unused;Connect Timeout=1;TrustServerCertificate=true";

    public static WebApplicationFactory<Program> Create(string connectionString = Unreachable, string environment = "Development") =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(host => host
            .UseEnvironment(environment)
            .UseSetting("ConnectionStrings:ColorlyDb", connectionString));
}

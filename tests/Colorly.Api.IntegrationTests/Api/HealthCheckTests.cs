using System.Net;
using Colorly.Api.IntegrationTests.Database;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Colorly.Api.IntegrationTests.Api;

public sealed class HealthCheckTests(DatabaseFixture database)
{
    // Port 1 refuses connections, which stands in for a database that is down.
    private const string Unreachable = "Server=localhost,1;User Id=sa;Password=unused;Connect Timeout=1;TrustServerCertificate=true";

    [Fact]
    public async Task Ready_is_healthy_when_the_database_answers() =>
        Assert.Equal((HttpStatusCode.OK, "Healthy"), await GetAsync("/health/ready", database.AppConnectionString));

    [Fact]
    public async Task Ready_is_unhealthy_when_the_database_is_down() =>
        Assert.Equal((HttpStatusCode.ServiceUnavailable, "Unhealthy"), await GetAsync("/health/ready", Unreachable));

    [Fact]
    public async Task Live_stays_healthy_when_the_database_is_down() =>
        Assert.Equal((HttpStatusCode.OK, "Healthy"), await GetAsync("/health/live", Unreachable));

    private static async Task<(HttpStatusCode, string)> GetAsync(string path, string connectionString)
    {
        await using var api = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(host => host.UseSetting("ConnectionStrings:ColorlyDb", connectionString));
        using var client = api.CreateClient();

        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }
}

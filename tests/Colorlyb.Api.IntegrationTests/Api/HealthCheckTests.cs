using System.Net;
using System.Net.Http.Json;
using Colorlyb.Api.Features.System;
using Colorlyb.Api.IntegrationTests.Database;

namespace Colorlyb.Api.IntegrationTests.Api;

public sealed class HealthCheckTests(DatabaseFixture database)
{
    // A queue that is down never answers, so its check ends at the timeout: 5 seconds unless a test says less.
    private static readonly Dictionary<string, string> ShortTimeout = new() { ["HealthChecks:TimeoutSeconds"] = "1" };

    [Fact]
    public async Task Ready_is_healthy_when_the_database_and_queue_answer()
    {
        var (status, body) = await GetAsync("/health/ready", database.AppConnectionString, database.ServiceBusConnectionString);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("Healthy", body.Status);
        Assert.Equal([new("database", "Healthy"), new("servicebus", "Healthy")], body.Checks);
    }

    [Fact]
    public async Task Ready_is_unhealthy_when_the_database_is_down_and_says_which()
    {
        var (status, body) = await GetAsync("/health/ready", ApiFactory.Unreachable, database.ServiceBusConnectionString);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
        Assert.Equal("Unhealthy", body.Status);
        Assert.Equal([new("database", "Unhealthy"), new("servicebus", "Healthy")], body.Checks);
    }

    [Fact]
    public async Task Ready_is_unhealthy_when_the_queue_is_down()
    {
        var (status, body) = await GetAsync("/health/ready", database.AppConnectionString, ApiFactory.UnreachableServiceBus);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
        Assert.Equal([new("database", "Healthy"), new("servicebus", "Unhealthy")], body.Checks);
    }

    [Fact]
    public async Task Live_stays_healthy_and_checks_nothing_when_everything_is_down()
    {
        var (status, body) = await GetAsync("/health/live", ApiFactory.Unreachable, ApiFactory.UnreachableServiceBus);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("Healthy", body.Status);
        Assert.Empty(body.Checks);
    }

    [Fact]
    public async Task A_failure_does_not_leak_connection_details()
    {
        await using var api = ApiFactory.Create(settings: ShortTimeout);
        using var client = api.CreateClient();

        using var response = await client.GetAsync("/health/ready", TestContext.Current.CancellationToken);
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal("""{"status":"Unhealthy","checks":[{"name":"database","status":"Unhealthy"},{"name":"servicebus","status":"Unhealthy"}]}""", json);
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    private static async Task<(HttpStatusCode, HealthResponse)> GetAsync(string path, string connectionString, string serviceBus)
    {
        await using var api = ApiFactory.Create(connectionString, serviceBus: serviceBus,
            settings: serviceBus == ApiFactory.UnreachableServiceBus ? ShortTimeout : null);
        using var client = api.CreateClient();

        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadFromJsonAsync<HealthResponse>(TestContext.Current.CancellationToken);
        return (response.StatusCode, body!);
    }
}

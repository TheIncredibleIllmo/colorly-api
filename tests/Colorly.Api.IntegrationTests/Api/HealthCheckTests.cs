using System.Net;
using System.Net.Http.Json;
using Colorly.Api.Features.System;
using Colorly.Api.IntegrationTests.Database;

namespace Colorly.Api.IntegrationTests.Api;

public sealed class HealthCheckTests(DatabaseFixture database)
{
    [Fact]
    public async Task Ready_is_healthy_when_the_database_answers()
    {
        var (status, body) = await GetAsync("/health/ready", database.AppConnectionString);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("Healthy", body.Status);
        Assert.Equal(new HealthCheckResultDto("database", "Healthy"), Assert.Single(body.Checks));
    }

    [Fact]
    public async Task Ready_is_unhealthy_when_the_database_is_down()
    {
        var (status, body) = await GetAsync("/health/ready", ApiFactory.Unreachable);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
        Assert.Equal("Unhealthy", body.Status);
        Assert.Equal(new HealthCheckResultDto("database", "Unhealthy"), Assert.Single(body.Checks));
    }

    [Fact]
    public async Task Live_stays_healthy_and_checks_nothing_when_the_database_is_down()
    {
        var (status, body) = await GetAsync("/health/live", ApiFactory.Unreachable);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("Healthy", body.Status);
        Assert.Empty(body.Checks);
    }

    [Fact]
    public async Task A_failure_does_not_leak_connection_details()
    {
        await using var api = ApiFactory.Create();
        using var client = api.CreateClient();

        using var response = await client.GetAsync("/health/ready", TestContext.Current.CancellationToken);
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal("""{"status":"Unhealthy","checks":[{"name":"database","status":"Unhealthy"}]}""", json);
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    private static async Task<(HttpStatusCode, HealthResponse)> GetAsync(string path, string connectionString)
    {
        await using var api = ApiFactory.Create(connectionString);
        using var client = api.CreateClient();

        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadFromJsonAsync<HealthResponse>(TestContext.Current.CancellationToken);
        return (response.StatusCode, body!);
    }
}

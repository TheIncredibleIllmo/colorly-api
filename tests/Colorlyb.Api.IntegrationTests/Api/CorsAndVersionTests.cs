using System.Net;
using System.Net.Http.Json;
using Colorlyb.Api.Features.System;

namespace Colorlyb.Api.IntegrationTests.Api;

public sealed class CorsAndVersionTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<HttpResponseMessage> PreflightAsync(string environment, string origin, IReadOnlyDictionary<string, string>? settings = null)
    {
        await using var api = ApiFactory.Create(environment: environment, settings: settings); // no database: a preflight reaches none
        using var client = api.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Options, "/api/v1/paints");
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", "GET");
        request.Headers.Add("Access-Control-Request-Headers", "authorization");
        return await client.SendAsync(request, Ct);
    }

    [Fact]
    public async Task The_local_web_app_may_call_the_API_in_Development_without_a_token()
    {
        using var response = await PreflightAsync("Development", "http://localhost:3000");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("http://localhost:3000", response.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.Contains("authorization", response.Headers.GetValues("Access-Control-Allow-Headers").Single(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Another_site_is_not_allowed()
    {
        using var response = await PreflightAsync("Development", "https://evil.example.com");

        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task Another_port_on_localhost_is_not_allowed_unless_it_is_configured()
    {
        using var refused = await PreflightAsync("Development", "http://localhost:4000");
        using var allowed = await PreflightAsync("Development", "http://localhost:4000",
            new Dictionary<string, string> { ["Cors:AllowedOrigins:0"] = "http://localhost:4000" });

        Assert.False(refused.Headers.Contains("Access-Control-Allow-Origin"));
        Assert.Equal("http://localhost:4000", allowed.Headers.GetValues("Access-Control-Allow-Origin").Single());
    }

    [Fact]
    public async Task Localhost_is_not_allowed_in_Production()
    {
        using var response = await PreflightAsync("Production", "http://localhost:3000");

        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task The_configured_origin_is_allowed_in_Production()
    {
        using var response = await PreflightAsync("Production", "https://www.example.com",
            new Dictionary<string, string> { ["Cors:AllowedOrigins:0"] = "https://www.example.com" });

        Assert.Equal("https://www.example.com", response.Headers.GetValues("Access-Control-Allow-Origin").Single());
    }

    [Fact]
    public async Task A_response_exposes_the_headers_the_web_app_reads()
    {
        await using var api = ApiFactory.Create();
        using var client = api.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/feature-flags");
        request.Headers.Add("Origin", "http://localhost:3000");

        using var response = await client.SendAsync(request, Ct);

        var exposed = response.Headers.GetValues("Access-Control-Expose-Headers").Single().Split(',', StringSplitOptions.TrimEntries);
        Assert.Equal(["ETag", "Retry-After"], exposed.Order());
    }

    [Fact]
    public async Task Version_is_anonymous_and_outside_the_versioned_path()
    {
        await using var api = ApiFactory.Create(environment: "Production");
        using var client = api.CreateClient();

        var version = await client.GetFromJsonAsync<VersionDto>("/version", Ct);

        Assert.Equal("Production", version!.Environment);
        Assert.False(string.IsNullOrWhiteSpace(version.Version));
        Assert.NotNull(version.BuiltAt);
    }
}

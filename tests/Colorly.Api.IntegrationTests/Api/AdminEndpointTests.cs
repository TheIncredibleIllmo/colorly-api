using Colorly.Api.Common.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Colorly.Api.IntegrationTests.Api;

public sealed class AdminEndpointTests
{
    [Theory]
    [InlineData("Development", true)]
    [InlineData("Production", false)]
    public async Task Admin_endpoints_are_mapped_in_development_only(string environment, bool mapped)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        builder.Services.AddApiVersioning();
        await using var app = builder.Build();

        app.MapEndpoints(typeof(AdminEndpointTests).Assembly);

        var routes = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Select(endpoint => endpoint.RoutePattern.RawText)
            .ToList();
        Assert.Contains("/api/v{version:apiVersion}/test-only/open", routes);
        Assert.Equal(mapped, routes.Contains("/api/v{version:apiVersion}/test-only/admin"));
    }

    private sealed class OpenEndpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) => app.MapGet("/test-only/open", () => "open");
    }

    private sealed class AdminEndpoint : IAdminEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) => app.MapGet("/test-only/admin", () => "admin");
    }
}

using Colorlyb.Api.Common.Endpoints;
using Colorlyb.Api.Common.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Colorlyb.Api.IntegrationTests.Api;

public sealed class AdminEndpointTests
{
    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task Admin_endpoints_require_the_admin_policy(string environment)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        builder.Services.AddApiVersioning();
        await using var app = builder.Build();

        app.MapEndpoints(typeof(AdminEndpointTests).Assembly);

        var policies = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .ToDictionary(
                endpoint => endpoint.RoutePattern.RawText!,
                endpoint => endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(data => data.Policy).ToList());
        Assert.Empty(policies["/api/v{version:apiVersion}/test-only/open"]);
        Assert.Equal([AuthPolicies.Admin], policies["/api/v{version:apiVersion}/test-only/admin"]);
    }

    [Fact]
    public async Task User_endpoints_require_sign_in_but_no_role()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.Services.AddApiVersioning();
        await using var app = builder.Build();

        app.MapEndpoints(typeof(AdminEndpointTests).Assembly);

        var endpoint = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Single(endpoint => endpoint.RoutePattern.RawText == "/api/v{version:apiVersion}/test-only/user");
        var authorize = Assert.Single(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>());
        Assert.Null(authorize.Policy);
        Assert.Null(authorize.Roles);
    }

    private sealed class UserEndpoint : IUserEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) => app.MapGet("/test-only/user", () => "user");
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

using System.Reflection;
using Asp.Versioning;
using Colorly.Api.Common.Identity;

namespace Colorly.Api.Common.Endpoints;

public static class EndpointExtensions
{
    public static void MapEndpoints(this WebApplication app, Assembly assembly)
    {
        var versions = app.NewApiVersionSet()
            .HasApiVersion(new ApiVersion(1.0))
            .ReportApiVersions()
            .Build();

        var api = app.MapGroup("/api/v{version:apiVersion}").WithApiVersionSet(versions);

        var admin = api.MapGroup("")
            .RequireAuthorization(AuthPolicies.Admin)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        var endpoints = assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && type.IsAssignableTo(typeof(IEndpoint)));

        foreach (var type in endpoints)
            ((IEndpoint)Activator.CreateInstance(type)!).MapEndpoint(type.IsAssignableTo(typeof(IAdminEndpoint)) ? admin : api);
    }
}

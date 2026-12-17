using System.Reflection;
using Asp.Versioning;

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

        var endpoints = assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && type.IsAssignableTo(typeof(IEndpoint)))
            .Where(type => app.Environment.IsDevelopment() || !type.IsAssignableTo(typeof(IAdminEndpoint)));

        foreach (var type in endpoints)
            ((IEndpoint)Activator.CreateInstance(type)!).MapEndpoint(api);
    }
}

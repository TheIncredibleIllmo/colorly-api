using System.Globalization;
using System.Reflection;

namespace Colorlyb.Api.Features.System;

/// <summary>What is running: the build number, the git commit, the environment and when it was built.</summary>
public sealed record VersionDto(string Version, string Commit, string Environment, DateTimeOffset? BuiltAt);

/// <summary>
/// GET /version, anonymous and outside /api/v1. The pipeline calls it after a deploy to check the new build is the one
/// running. See docs/devops/versioning.md.
/// </summary>
public static class GetVersion
{
    public static VersionDto Read(Assembly assembly, string environment)
    {
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
        // "0.1.42+a1b2c3d4e5f6": the number, then the commit the SDK adds.
        var parts = informational.Split('+', 2);
        var commit = parts.Length > 1 ? parts[1][..Math.Min(7, parts[1].Length)] : "unknown";

        var builtAt = assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(attribute => attribute.Key == "BuiltAt")?.Value;

        return new VersionDto(
            parts[0], commit, environment,
            DateTimeOffset.TryParse(builtAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time) ? time : null);
    }

    public static void MapVersionEndpoint(this IEndpointRouteBuilder app)
    {
        var dto = Read(typeof(Program).Assembly, app.ServiceProvider.GetRequiredService<IHostEnvironment>().EnvironmentName);

        app.MapGet("/version", () => Results.Json(dto))
            .WithName("GetVersion")
            .WithTags("Health")
            .WithSummary("The running build: version, commit, environment and build time")
            .Produces<VersionDto>();
    }
}

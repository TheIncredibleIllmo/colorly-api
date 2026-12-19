using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Colorlyb.Api.Features.System;

public sealed record HealthCheckResultDto(string Name, string Status);

/// <summary>Statuses only: these endpoints are anonymous, so no exception or connection details.</summary>
public sealed record HealthResponse(string Status, IReadOnlyList<HealthCheckResultDto> Checks);

public static class Health
{
    public static void MapHealthEndpoints(this IEndpointRouteBuilder app)
    {
        var health = app.MapGroup("/health").WithTags("Health");

        // Liveness calls no dependency, so a database outage does not get every instance restarted.
        health.MapGet("/live", (HealthCheckService checks, HttpContext context, CancellationToken ct) =>
                CheckAsync(checks, context, _ => false, ct))
            .WithName("GetLiveness")
            .WithSummary("Is the API process running?")
            .Produces<HealthResponse>();

        health.MapGet("/ready", (HealthCheckService checks, HttpContext context, CancellationToken ct) =>
                CheckAsync(checks, context, check => check.Tags.Contains("ready"), ct))
            .WithName("GetReadiness")
            .WithSummary("Can the API reach its dependencies?")
            .Produces<HealthResponse>()
            .Produces<HealthResponse>(StatusCodes.Status503ServiceUnavailable);
    }

    private static async Task<IResult> CheckAsync(
        HealthCheckService checks, HttpContext context, Func<HealthCheckRegistration, bool> include, CancellationToken ct)
    {
        var report = await checks.CheckHealthAsync(include, ct);
        var response = new HealthResponse(
            report.Status.ToString(),
            [.. report.Entries.Select(entry => new HealthCheckResultDto(entry.Key, entry.Value.Status.ToString()))]);

        context.Response.Headers.CacheControl = "no-store";
        return Results.Json(response, statusCode: report.Status == HealthStatus.Unhealthy
            ? StatusCodes.Status503ServiceUnavailable
            : StatusCodes.Status200OK);
    }
}

using Colorlyb.Core.Search;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Colorlyb.Api.Common.Search;

/// <summary>
/// On start, gets the search index ready: creates it with its settings and, when it is empty (a new engine, or one that
/// lost its volume), fills it from the database. The engine may start after the API, so it tries for a while. Until it
/// succeeds, searches use SQL.
/// </summary>
public sealed class PaintSearchBootstrap(IServiceScopeFactory scopes, ILogger<PaintSearchBootstrap> logger) : BackgroundService
{
    private static readonly TimeSpan GiveUpAfter = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var started = DateTime.UtcNow;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var indexed = await scope.ServiceProvider.GetRequiredService<IPaintSearch>().EnsureReadyAsync(fillWhenEmpty: true, stoppingToken);
                logger.LogInformation(indexed > 0 ? "Search index was empty; indexed {Indexed} paints" : "Search index is ready", indexed);
                return;
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                if (DateTime.UtcNow - started > GiveUpAfter)
                {
                    logger.LogError(exception, "Search index is not ready after {Minutes} minutes; searches use SQL until the engine is back and an Admin reindexes", GiveUpAfter.TotalMinutes);
                    return;
                }
                logger.LogInformation("Search engine not ready yet ({Reason}); trying again", exception.Message);
                try { await Task.Delay(Pause, stoppingToken); } catch (OperationCanceledException) { return; }
            }
        }
    }
}

/// <summary>Reports the engine as Degraded, never Unhealthy: the API works without it, so it must not be taken out of rotation.</summary>
public sealed class MeilisearchHealthCheck(MeilisearchState state) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        try
        {
            await state.Client.HealthAsync(ct);
            return HealthCheckResult.Healthy();
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            return HealthCheckResult.Degraded("Search is down; text search uses SQL.", exception);
        }
    }
}

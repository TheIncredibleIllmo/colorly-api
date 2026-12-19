using Colorlyb.Core;
using Microsoft.Data.SqlClient;

namespace Colorlyb.Api.Common.Resilience;

/// <summary>
/// Runs the endpoint again after a transient SQL error (Azure SQL throttling or failover, a timeout, a deadlock), up to
/// three times with short pauses. Applied to every API route. See docs/architecture/resiliency.md.
/// </summary>
/// <remarks>
/// The whole endpoint runs again, as a single handler did under Wolverine: every handler's SQL work is one stored
/// procedure call per step, and the procedures own their transactions, so a rerun repeats only what was rolled back.
/// </remarks>
public sealed class TransientSqlRetryFilter(TimeProvider time, ILogger<TransientSqlRetryFilter> logger) : IEndpointFilter
{
    private static readonly TimeSpan[] Pauses =
        [TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(250)];

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await next(context);
            }
            catch (SqlException error) when (attempt < Pauses.Length && SqlErrors.IsTransient(error))
            {
                logger.LogWarning(error, "Transient SQL error {Number} on {Path}; attempt {Attempt} of {Attempts}",
                    error.Number, context.HttpContext.Request.Path, attempt + 2, Pauses.Length + 1);
                await Task.Delay(Pauses[attempt], time, context.HttpContext.RequestAborted);
            }
        }
    }
}

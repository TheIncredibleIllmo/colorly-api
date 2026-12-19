# Resiliency: Polly (via Microsoft.Extensions.Resilience)

Resolves pendings #14 ("Polly or similar library for retry and resiliency is required").

## Library choice

Use **`Microsoft.Extensions.Http.Resilience`** and **`Microsoft.Extensions.Resilience`** rather than raw Polly. Both are built directly on Polly v8 under the hood, but give a standard-library-shaped API (`AddStandardResilienceHandler()`, `ResiliencePipelineBuilder`) that's the current Microsoft-recommended way to apply Polly in .NET 8+, wires into `IHttpClientFactory` with one line, and emits its own OpenTelemetry metrics/traces without extra glue — which matters given [telemetry-strategy.md](../observability/telemetry-strategy.md) already standardizes on OpenTelemetry. Raw `Polly.Core` remains available underneath for any bespoke pipeline (e.g. the SQL Server call path below) that the standard handler doesn't cover.

## Where resiliency applies

| Call | Policy | Why |
|---|---|---|
| Outbound HTTP to any third-party API (Warhammer 40K faction data, Azure AI Document Intelligence for Existences OCR) | Standard resilience handler: retry (3x, exponential backoff + jitter) → circuit breaker → timeout | Third-party APIs are the least reliable dependency; a transient blip shouldn't surface as a user-facing error |
| Dapper calls to Azure SQL Database | Retry (3x, exponential backoff) on transient SQL errors (40613, 40197, 10928/10929, connection reset) only — never retry on constraint violations or syntax errors | Azure SQL throttles/reconfigures connections under load; these specific error codes are Microsoft's documented list of retryable conditions |
| Azure Service Bus send/receive | Retry via the Service Bus SDK's built-in `ServiceBusRetryOptions` (already Polly-shaped) | Avoid double-wrapping — configure the SDK's native retry rather than adding a second resilience layer on top |
| Redis cache get/set | Fallback-to-source on failure, no retry | A cache miss/failure should degrade to hitting the DB directly, not retry the cache and add latency for a non-critical path |

## Implementation pattern

```csharp
// Program.cs
builder.Services.AddHttpClient("Warhammer40kApi")
    .AddStandardResilienceHandler(options =>
    {
        options.Retry.MaxRetryAttempts = 3;
        options.Retry.BackoffType = DelayBackoffType.Exponential;
        options.Retry.UseJitter = true;
        options.CircuitBreaker.FailureRatio = 0.5;
        options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(5);
    });
```

```csharp
// SQL retry is one endpoint filter on the versioned route group — Common/Resilience/TransientSqlRetryFilter.cs,
// registered in Common/Endpoints/EndpointExtensions.cs. It reruns the endpoint after a transient error,
// pausing 50, 100 and 250 ms (three retries), and lets everything else through.
public sealed class TransientSqlRetryFilter(TimeProvider time, ILogger<TransientSqlRetryFilter> logger) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        for (var attempt = 0; ; attempt++)
        {
            try { return await next(context); }
            catch (SqlException error) when (attempt < Pauses.Length && SqlErrors.IsTransient(error))
            {
                await Task.Delay(Pauses[attempt], time, context.HttpContext.RequestAborted);
            }
        }
    }
}

// Transient Azure SQL error numbers (Colorlyb.Core/SqlErrors.cs, shared with the Functions importer):
//   40613, 40197, 10928, 10929, 1205 (deadlock victim), -2 (timeout) — never constraint violations or syntax errors
```

## What's explicitly out of scope for MVP

- No bulkhead isolation policy (separate thread-pool partitioning) — the traffic volume for an MVP doesn't justify it; revisit if a single slow dependency starts starving unrelated requests.
- No custom circuit breaker dashboard — the standard resilience handler's OpenTelemetry metrics feed directly into the existing [telemetry stack](../observability/telemetry-strategy.md), so a second bespoke dashboard would be duplicate effort.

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
// SQL retry is a Wolverine error-handling policy, not a hand-written pipeline behavior —
// see docs/architecture/backend-architecture.md ("Pipeline") for where WolverineSetup lives.
// Wolverine applies retry-style policies to IMessageBus.InvokeAsync, which is how every endpoint dispatches.
opts.Policies.OnException<SqlException>()   // narrow to the transient numbers below via Wolverine's filter overloads
    .RetryWithCooldown(50.Milliseconds(), 100.Milliseconds(), 250.Milliseconds());

// Transient Azure SQL error numbers (the filter this policy must express):
//   40613, 40197, 10928, 10929, -2  — never constraint violations or syntax errors
//
// FALLBACK if Wolverine's exception filters can't express the number check: keep the Polly pipeline and
// call it from a shared Dapper helper used by every handler.
public static class SqlRetry
{
    private static readonly ResiliencePipeline Pipeline = new ResiliencePipelineBuilder()
        .AddRetry(new RetryStrategyOptions
        {
            ShouldHandle = new PredicateBuilder().Handle<SqlException>(IsTransient),
            MaxRetryAttempts = 3,
            BackoffType = DelayBackoffType.Exponential
        })
        .Build();

    public static ValueTask<T> ExecuteAsync<T>(Func<CancellationToken, ValueTask<T>> action, CancellationToken ct) =>
        Pipeline.ExecuteAsync(action, ct);

    private static bool IsTransient(SqlException ex) =>
        new[] { 40613, 40197, 10928, 10929, -2 }.Contains(ex.Number);
}
```

## What's explicitly out of scope for MVP

- No bulkhead isolation policy (separate thread-pool partitioning) — the traffic volume for an MVP doesn't justify it; revisit if a single slow dependency starts starving unrelated requests.
- No custom circuit breaker dashboard — the standard resilience handler's OpenTelemetry metrics feed directly into the existing [telemetry stack](../observability/telemetry-strategy.md), so a second bespoke dashboard would be duplicate effort.

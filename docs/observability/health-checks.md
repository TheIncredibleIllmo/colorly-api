# Health Checks

## Library

Built-in `Microsoft.Extensions.Diagnostics.HealthChecks`, extended with the community `AspNetCore.HealthChecks.*` package family ("Xabaril") for the specific dependencies this project has — no bespoke health-check code needed for any of them.

## Two endpoints, not one

| Endpoint | Checks | Used by |
|---|---|---|
| `/health/live` | Nothing but "is the process running" — no dependency calls | Azure App Service's built-in health-check probe (see below) |
| `/health/ready` | Every dependency tagged `ready` (table below) | Local Aspire dashboard, CI post-deploy smoke gate |

The split matters: if `/health/live` also checked SQL/Redis/Service Bus, a transient dependency blip would make App Service think every instance is unhealthy and cycle all of them simultaneously — the opposite of what a health check is for. Liveness answers "should this instance be killed and restarted," readiness answers "should this instance receive traffic."

## What's checked

| Dependency | Check | Tag |
|---|---|---|
| Azure SQL Database | `AddSqlServer()` — lightweight `SELECT 1` | `ready` |
| Azure Cache for Redis | `AddRedis()` — `PING` | `ready` |
| Azure Service Bus | `AddAzureServiceBusQueue()` per queue (see [messaging.md](../architecture/messaging.md)) | `ready` |
| Azure SignalR Service | **Not checked** | — |
| Outbound third-party API (Warhammer 40K data) | **Not checked** | — |
| Azure AI Document Intelligence (Existences OCR) | **Not checked** | — |

SignalR, Document Intelligence and the third-party API are deliberately excluded from readiness (if OCR is down, "Read code" fails but barcode scanning and manual entry still work), for the same reason they get degrade-gracefully treatment in [resiliency.md](../architecture/resiliency.md): a SignalR outage only delays the async recipe-conversion and import-progress events, and the third-party API is wrapped in its own Polly pipeline — neither should take the whole app out of rotation over a dependency the app already knows how to work around.

## Implementation

```csharp
// Program.cs
builder.Services.AddHealthChecks()
    .AddSqlServer(builder.Configuration.GetConnectionString("ColorlyDb")!, tags: ["ready"])
    .AddRedis(builder.Configuration.GetConnectionString("cache")!, tags: ["ready"])
    .AddAzureServiceBusQueue(
        builder.Configuration["ServiceBus:ConnectionString"]!,
        queueName: "paint-equivalency-recompute",
        tags: ["ready"]);

var app = builder.Build();

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });
```

## .NET Aspire integration

The Aspire dashboard already surfaces a per-resource health indicator (see [dotnet-aspire.md](../architecture/dotnet-aspire.md#aspire-dashboard)) — these are the checks that power the API resource's indicator once `AddServiceDefaults()` (Aspire's shared `ServiceDefaults` project) is wired into `Program.cs`. `AddServiceDefaults()` auto-registers `/health` and `/alive` with sensible tag defaults; the checks above extend that default set with this project's actual dependencies rather than replacing it.

## Azure App Service integration

App Service's own "Health check" feature polls a configured path and takes an unhealthy instance out of load-balancer rotation automatically. It's pointed at `/health/live` (not `/health/ready`, per the split above) via Terraform:

```hcl
# infra/terraform/modules/app-service/main.tf
resource "azurerm_linux_web_app" "api" {
  # ...
  site_config {
    health_check_path                = "/health/live"
    health_check_eviction_time_in_min = 5
  }
}
```

See [terraform-strategy.md](../infrastructure/terraform-strategy.md) for the rest of the `app-service` module.

## CI/CD gate

After each deploy, the pipeline polls `/health/ready` before running Playwright E2E — a freshly deployed instance that can't reach SQL/Redis/Service Bus fails fast and obviously, instead of every E2E test failing downstream with a confusing timeout. See [ci-cd-strategy.md](../devops/ci-cd-strategy.md).

## Telemetry

A health check's status *transition* (Healthy → Degraded/Unhealthy or back) is logged as a structured Seq/OpenTelemetry event — not polled as a metric on every check interval, which would just be noise. See [telemetry-strategy.md](telemetry-strategy.md).

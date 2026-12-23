# Telemetry Strategy: Seq + OpenTelemetry + Azure Monitor

Resolves pendings #6 ("Seq and distributed telemetry").

> **Current implementation (2026-12-18):** OpenTelemetry logs, traces and metrics in the API and the Functions worker, set up once in `Colorly.ServiceDefaults` (`AddColorlyTelemetry`): ASP.NET Core (health probes left out), HttpClient, SqlClient, runtime metrics and the Azure SDK's sources (Service Bus, Blob Storage). They export over OTLP when `OTEL_EXPORTER_OTLP_ENDPOINT` is set, which the AppHost does, so locally everything is in the Aspire dashboard. The Service Bus SDK writes the upload's trace context on every queued batch (`Diagnostic-Id`; tested in `CatalogImportRobustnessTests`), and the Functions host (`"telemetryMode": "OpenTelemetry"` in `host.json`) and worker (`UseFunctionsWorkerDefaults`) continue it. The switch the Azure SDK needs for this (`Azure.Experimental.EnableActivitySource`) is set for every program in `Directory.Build.props`. **Azure Monitor:** the API sends traces, metrics and logs to Application Insights whenever `APPLICATIONINSIGHTS_CONNECTION_STRING` is set (`AddColorlyTelemetry(azureMonitor: true)`; Terraform sets it on the deployed apps, a laptop does not have it). The Functions worker leaves it off because its host already reports. Before 2026-12-23 the deployed API sent nothing, so only the Functions app showed in Application Insights. **Landing page:** its visits go to the same Application Insights without cookies or an identifier for the visitor. **Alerts:** `infra/terraform/modules/alerts` adds an email action group and seven metric alerts (API 5xx, unusually many refused requests (4xx), API response time, plan CPU and memory, database size and load); they exist only when `alert_emails` is set. **Not built:** Serilog and Seq (the Aspire dashboard covers local structured logs for now).

## Three signal types, three tools, one pipeline

| Signal | Tool | Why |
|---|---|---|
| Structured logs | Serilog → Seq | Seq's query language (structured, per-property filtering) is far better for "show me every failed `MatchColorQuery` for user X in the last hour" than raw Application Insights log search, and it's cheap/self-hostable for an MVP-scale team |
| Traces & metrics | OpenTelemetry SDK → Azure Monitor (via `Azure.Monitor.OpenTelemetry.AspNetCore`) | OpenTelemetry is the vendor-neutral instrumentation layer; Azure Monitor is the sink, since the rest of the stack is already Azure. Using OTel instead of the Application Insights SDK directly means the same instrumentation code also works if the sink ever changes (e.g. to Grafana/Tempo) |
| Frontend errors/performance | Application Insights browser SDK (`@microsoft/applicationinsights-web`) | The web app is hosted on Azure App Service ([../devops/hosting-and-domain.md](../devops/hosting-and-domain.md)), so Application Insights is the natural fit; `colorly-web` loads the runtime connection string from `GET /api/config/telemetry`, tags events with `ai.cloud.role = colorly-web` and the build version (`NEXT_PUBLIC_APP_VERSION`), and sends W3C `traceparent` headers to `Colorly.Api` for end-to-end transaction correlation (stayed off locally/E2E when `APPLICATIONINSIGHTS_CONNECTION_STRING` is unset) |

The original doc's "Serilog + Application Insights" line becomes "Serilog → Seq (logs) + OpenTelemetry → Azure Monitor (traces/metrics)" — Application Insights doesn't disappear, it becomes the trace/metric *backend* behind OpenTelemetry rather than the logging destination.

## Environments

The deployed dev API exports traces and metrics to the **Application Insights / Log Analytics resource in the `dev` environment**. A laptop does the same only when a connection string is configured (User Secrets or the dev vault); otherwise the exporter isn't registered. The Aspire dashboard still runs locally and is the faster feedback loop while coding. Tag every export so shared dev data stays readable: `service.name = Colorly.Api`, `deployment.environment = Development`, plus a `developer` attribute (the OS user name) on local runs, and never mix dev and prod in one workspace (separate resources per [../devops/environments.md](../devops/environments.md)). Seq runs as a local container (and in Azure per the deployment plan). Application Insights charges for ingestion beyond its free allowance *(verify the current free amount)*, so keep dev sampling on.

## Why not just Application Insights for everything

Application Insights can technically hold logs too, but its log query experience (KQL over a general-purpose log table) is worse for the kind of "trace one user's color-match request end to end" debugging this app needs during MVP development than Seq's purpose-built structured log UI. Splitting logs (Seq) from traces/metrics (Azure Monitor) is a deliberate trade of "one pane of glass" for "the right tool per signal" — acceptable at this team size, revisit if the team grows enough that unifying dashboards becomes the bigger cost.

## Setup sketch

```csharp
// Program.cs
builder.Host.UseSerilog((context, services, config) => config
    .ReadFrom.Configuration(context.Configuration)
    .WriteTo.Seq(context.Configuration["Seq:ServerUrl"]!)
    .Enrich.FromLogContext()
    .Enrich.WithProperty("Service", "Colorly.Api")
    .Enrich.WithProperty("Version", AppVersion.Current));

builder.Services.AddOpenTelemetry()
    .ConfigureResource(r => r.AddService("Colorly.Api", serviceVersion: AppVersion.Current)) // build version from the assembly — see ../devops/versioning.md
    .WithTracing(t => t
        .AddAspNetCoreInstrumentation()
        .AddSqlClientInstrumentation()
        .AddSource("Azure.Messaging.ServiceBus.*")) // queue sends, so a trace continues into the Function
    .WithMetrics(m => m
        .AddAspNetCoreInstrumentation()
        .AddRuntimeInstrumentation())
    .UseAzureMonitor();
```

## Distributed tracing across the whole request

A single color-match request now spans: Next.js → API → handler → Dapper/SQL Server → (cache hit/miss) → Redis. `AddAspNetCoreInstrumentation()` and `AddSqlClientInstrumentation()` (see [../architecture/backend-architecture.md](../architecture/backend-architecture.md#pipeline-validation-retries-and-tracing-the-one-cross-cutting-layer)) mean all of that shows up as one connected trace in both the local Aspire dashboard and, once deployed, Azure Monitor's transaction search — see [../architecture/dotnet-aspire.md](../architecture/dotnet-aspire.md) for why local and production tracing share the same instrumentation.

## Async paths

Azure Functions triggered from Service Bus ([../architecture/messaging.md](../architecture/messaging.md)) propagate the trace context from the originating API request via the Service Bus message's `Diagnostic-Id` property, so a recipe-conversion request that fans out to a queued function still traces as one logical operation end to end, not two disconnected traces.

## Alerting

Azure Monitor alert rules (provisioned via the `monitor` Terraform module, see [../infrastructure/terraform-strategy.md](../infrastructure/terraform-strategy.md)) on: p95 latency > 500ms for `match-color`, error rate > 1%, and any message landing in a Service Bus dead-letter queue.

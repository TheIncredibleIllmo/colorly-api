using Azure.Monitor.OpenTelemetry.Exporter;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Colorly.ServiceDefaults;

/// <summary>
/// Logs, traces and metrics through OpenTelemetry. Locally the AppHost sets OTEL_EXPORTER_OTLP_ENDPOINT and
/// OTEL_SERVICE_NAME, so everything shows in the Aspire dashboard; with no endpoint nothing is exported, but traces are
/// still recorded, so the trace context still travels on queued messages. See docs/observability/telemetry-strategy.md.
/// </summary>
public static class TelemetrySetup
{
    /// <summary>
    /// The Azure SDK's activity sources: Service Bus sends and receives, Blob Storage calls. They report only with the
    /// runtime switch Azure.Experimental.EnableActivitySource, set for every program in Directory.Build.props.
    /// </summary>
    public const string AzureSdkSources = "Azure.*";

    /// <summary>The setting App Service gives every app that Terraform connects to Application Insights.</summary>
    public const string AppInsightsSetting = "APPLICATIONINSIGHTS_CONNECTION_STRING";

    /// <summary>Whether the Application Insights connection string is set, so the Azure Monitor exporter should be added.</summary>
    public static bool HasAppInsights(IConfiguration configuration) => !string.IsNullOrWhiteSpace(configuration[AppInsightsSetting]);

    /// <param name="builder">The host builder.</param>
    /// <param name="tracing">More trace sources or instrumentation for this program.</param>
    /// <param name="metrics">More meters or instrumentation for this program.</param>
    /// <param name="azureMonitor">
    /// Send traces, metrics and logs to Application Insights when its connection string is set. The Functions worker
    /// leaves it off: its host already reports to Application Insights.
    /// </param>
    public static TBuilder AddColorlyTelemetry<TBuilder>(
        this TBuilder builder,
        Action<TracerProviderBuilder>? tracing = null,
        Action<MeterProviderBuilder>? metrics = null,
        bool azureMonitor = false) where TBuilder : IHostApplicationBuilder
    {
        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.IncludeFormattedMessage = true;
            logging.IncludeScopes = true;
        });

        var telemetry = builder.Services.AddOpenTelemetry()
            // App Service sets no OTEL_SERVICE_NAME, so Application Insights showed "unknown_service:dotnet" as the role name.
            .ConfigureResource(resource => resource.AddService(builder.Environment.ApplicationName))
            .WithTracing(tracer =>
            {
                tracer.AddSource(builder.Environment.ApplicationName)
                    .AddSource(AzureSdkSources)
                    .AddHttpClientInstrumentation()
                    .AddSqlClientInstrumentation();
                tracing?.Invoke(tracer);
            })
            .WithMetrics(meter =>
            {
                meter.AddHttpClientInstrumentation()
                    .AddRuntimeInstrumentation();
                metrics?.Invoke(meter);
            });

        if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
            telemetry.UseOtlpExporter();

        if (azureMonitor && HasAppInsights(builder.Configuration))
            telemetry.UseAzureMonitorExporter(options => options.ConnectionString = builder.Configuration[AppInsightsSetting]);

        return builder;
    }
}

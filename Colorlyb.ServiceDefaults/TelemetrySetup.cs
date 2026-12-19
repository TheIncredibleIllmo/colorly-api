using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Colorlyb.ServiceDefaults;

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

    public static TBuilder AddColorlybTelemetry<TBuilder>(
        this TBuilder builder,
        Action<TracerProviderBuilder>? tracing = null,
        Action<MeterProviderBuilder>? metrics = null) where TBuilder : IHostApplicationBuilder
    {
        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.IncludeFormattedMessage = true;
            logging.IncludeScopes = true;
        });

        var telemetry = builder.Services.AddOpenTelemetry()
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

        return builder;
    }
}

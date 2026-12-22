using System.Data;
using Colorly.Core;
using Colorly.Core.Search;
using Colorly.ServiceDefaults;
using Microsoft.Azure.Functions.Worker.OpenTelemetry;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

EntraSqlAuthenticationProvider.Register();

var builder = FunctionsApplication.CreateBuilder(args);

// The worker's spans continue the trace the Functions host started from the message's Diagnostic-Id, which the API's
// send wrote: one trace from the upload to the last imported row. See docs/observability/telemetry-strategy.md.
builder.AddColorlyTelemetry();
builder.Services.AddOpenTelemetry().UseFunctionsWorkerDefaults();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IDbConnection>(services =>
    new SqlConnection(services.GetRequiredService<IConfiguration>().GetConnectionString("ColorlyDb")));

// Imported paints are indexed for search; without Meilisearch:Url nothing is, and the API's text filter is SQL.
builder.Services.AddPaintSearch(builder.Configuration.GetSection(MeilisearchOptions.Section).Get<MeilisearchOptions>() ?? new MeilisearchOptions());

builder.Build().Run();

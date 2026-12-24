using System.Data;
using System.Text.Json.Serialization;
using Azure.Identity;
using Colorly.Api.Common.Avatars;
using Colorly.Api.Common.Caching;
using Colorly.Api.Common.Colors;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Cors;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.ErrorHandling;
using Colorly.Api.Common.Hosting;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.Messaging;
using Colorly.Api.Common.Ocr;
using Colorly.Api.Common.ProjectPhotos;
using Colorly.Api.Common.RateLimiting;
using Colorly.Api.Common.Search;
using Colorly.Api.Common.Storage;
using Colorly.Api.Features.Admin;
using Colorly.Api.Features.Brands;
using Colorly.Api.Features.Media;
using Colorly.Api.Features.System;
using Colorly.Core;
using Colorly.Core.Search;
using Colorly.ServiceDefaults;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.FeatureManagement;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Scalar.AspNetCore;

EntraSqlAuthenticationProvider.Register();

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false); // do not name the server software

// Logs, traces and metrics to the Aspire dashboard locally; see docs/observability/telemetry-strategy.md.
builder.AddColorlyTelemetry(
    tracing: tracer => tracer.AddAspNetCoreInstrumentation(options =>
        options.Filter = context => !context.Request.Path.StartsWithSegments("/health")), // probes, every few seconds
    metrics: meter => meter.AddAspNetCoreInstrumentation(),
    azureMonitor: true); // the deployed app has the Application Insights setting; a laptop does not

// The AppHost injects the connection string; see docs/architecture/dotnet-aspire.md.
// How long a dependency that does not answer may hold /health/ready.
var healthTimeout = TimeSpan.FromSeconds(builder.Configuration.GetValue("HealthChecks:TimeoutSeconds", 5));
var healthChecks = builder.Services.AddHealthChecks()
    .AddSqlServer(
        services => services.GetRequiredService<IConfiguration>().GetConnectionString("ColorlyDb")
            ?? throw new InvalidOperationException("Connection string 'ColorlyDb' is not configured."),
        name: "database",
        tags: ["ready"],
        timeout: healthTimeout);
var serviceBusSetting = builder.Configuration.GetConnectionString(ServiceBusConnection.ConnectionName);
if (serviceBusSetting is { Length: > 0 } && !ServiceBusConnection.IsConnectionString(serviceBusSetting))
{
    healthChecks.AddAzureServiceBusQueue(
        services => services.GetRequiredService<IConfiguration>().GetConnectionString(ServiceBusConnection.ConnectionName)!,
        _ => CatalogImportQueue.Name,
        _ => new DefaultAzureCredential(),
        options => options.UsePeekMode = true, // reads the queue without needing management rights
        name: "servicebus",
        tags: ["ready"],
        timeout: healthTimeout);
}
else
{
    healthChecks.AddAzureServiceBusQueue(
        services => services.GetRequiredService<IConfiguration>().GetConnectionString(ServiceBusConnection.ConnectionName)!,
        _ => CatalogImportQueue.Name,
        options => options.UsePeekMode = true, // reads the queue without needing management rights
        name: "servicebus",
        tags: ["ready"],
        timeout: healthTimeout);
}

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<Colorly.Api.Features.Admin.ImportCacheFlush>();
builder.Services.AddScoped<IDbConnection>(services =>
    new SqlConnection(services.GetRequiredService<IConfiguration>().GetConnectionString("ColorlyDb")));
// Endpoints call their handlers directly; validators run in the endpoint first. See docs/architecture/backend-architecture.md.
builder.Services.AddValidators(typeof(Program).Assembly);
builder.Services.AddCatalogImportSender(builder.Configuration);

builder.Services.AddApiVersioning(options => options.ReportApiVersions = true)
    .AddApiExplorer(options =>
    {
        options.GroupNameFormat = "'v'VVV";
        options.SubstituteApiVersionInUrl = true;
    });
// Numbers are numbers: the Web defaults also accept "12" for 12, which made every integer "integer or string" in the
// OpenAPI document and so `number | string` in the web app's generated types.
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict);
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();
builder.AddColorlyCors();
builder.AddColorlyAuthentication();
builder.AddColorlyRateLimiting();
builder.Services.AddCatalogCache(builder.Configuration); // see docs/architecture/caching-strategy.md
builder.Services.AddScoped<CatalogColors>();
var blobs = BlobStorage.CreateClient(builder.Configuration);
builder.Services.AddAvatarStore(blobs);                  // profile photos, see docs/architecture/user-avatar-storage.md
builder.Services.AddBrandLogoStore(blobs);               // brand logos, in their own container of the same account
builder.Services.AddProjectPhotoStore(blobs);            // photos of painting projects: private, never through GET /media
builder.Services.AddMediaReader(blobs);                  // GET /media: how a phone reads the local emulator's pictures
builder.Services.AddIdentityAdmin(builder.Configuration); // roles and account deletion through Microsoft Graph

// Flags come from the FeatureManagement section of appsettings.json; see docs/architecture/feature-flags.md.
builder.Services.AddFeatureManagement();

// Reading a code from a photo needs a Document Intelligence resource. Without one the route answers 503.
if (builder.Configuration[DocumentIntelligenceTextReader.EndpointSetting] is { Length: > 0 } ocrEndpoint)
{
    var credential = builder.Environment.IsDevelopment() && !builder.Configuration.IsHostedInAzure()
        ? DocumentIntelligenceTextReader.LocalCredential()
        : null;
    builder.Services.AddSingleton(DocumentIntelligenceTextReader.CreateClient(ocrEndpoint, credential));
    builder.Services.AddSingleton<ITextReader, DocumentIntelligenceTextReader>();
}
else
{
    builder.Services.AddSingleton<ITextReader, UnconfiguredTextReader>();
}
// Typo-tolerant text search. Without Meilisearch:Url every text filter is the SQL LIKE; see docs/architecture/search-strategy.md.
var search = builder.Configuration.GetSection(MeilisearchOptions.Section).Get<MeilisearchOptions>() ?? new MeilisearchOptions();
builder.Services.AddPaintSearch(search);
if (search.IsConfigured)
{
    builder.Services.AddHealthChecks().AddCheck<MeilisearchHealthCheck>("search", HealthStatus.Degraded, tags: ["ready"]);
    if (builder.Configuration.GetValue("Meilisearch:BootstrapOnStart", true))
        builder.Services.AddHostedService<PaintSearchBootstrap>();
}
builder.Services.AddOpenApi("v1", options => options.AddSignIn(builder.Configuration));

var app = builder.Build();

app.UseVisitorAddress(); // first: the limits and the logs need the visitor's address
app.UseSecurityHeaders();
app.UseExceptionHandler();
app.UseCors(); // before sign-in: a browser's preflight request carries no token
app.UseAuthentication();
app.UseRateLimiter(); // knows the user, and counts refused calls too
app.UseAuthorization();
app.UseMiddleware<UserProvisioningMiddleware>();

// A laptop only: the deployed dev API runs in Production mode. See docs/api/openapi-tooling.md.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();            // /openapi/v1.json
    app.MapScalarApiReference(options => options.AddSignIn(app.Configuration)); // /scalar
}

app.MapHealthEndpoints();
app.MapVersionEndpoint();
app.MapEndpoints(typeof(Program).Assembly);

await app.RunAsync();

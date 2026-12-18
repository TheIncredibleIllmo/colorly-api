using System.Data;
using Colorly.Api.Common.Avatars;
using Colorly.Api.Common.Caching;
using Colorly.Api.Common.Cors;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.ErrorHandling;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.Ocr;
using Colorly.Api.Common.RateLimiting;
using Colorly.Api.Common.Search;
using Colorly.Api.Common.Wolverine;
using Colorly.Api.Features.System;
using Colorly.Core;
using Colorly.Core.Search;
using JasperFx;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.FeatureManagement;
using Scalar.AspNetCore;
using Wolverine;

var builder = WebApplication.CreateBuilder(args);

// The AppHost injects the connection string; see docs/architecture/dotnet-aspire.md.
// How long a dependency that does not answer may hold /health/ready.
var healthTimeout = TimeSpan.FromSeconds(builder.Configuration.GetValue("HealthChecks:TimeoutSeconds", 5));
builder.Services.AddHealthChecks()
    .AddSqlServer(
        services => services.GetRequiredService<IConfiguration>().GetConnectionString("ColorlyDb")
            ?? throw new InvalidOperationException("Connection string 'ColorlyDb' is not configured."),
        name: "database",
        tags: ["ready"],
        timeout: healthTimeout)
    .AddAzureServiceBusQueue(
        services => services.GetRequiredService<IConfiguration>().GetConnectionString("servicebus")!,
        _ => CatalogImportQueue.Name,
        options => options.UsePeekMode = true, // reads the queue without needing management rights
        name: "servicebus",
        tags: ["ready"],
        timeout: healthTimeout);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IDbConnection>(services =>
    new SqlConnection(services.GetRequiredService<IConfiguration>().GetConnectionString("ColorlyDb")));
builder.Host.UseWolverine(options => WolverineSetup.Configure(options, builder.Configuration, builder.Environment));

builder.Services.AddApiVersioning(options => options.ReportApiVersions = true)
    .AddApiExplorer(options =>
    {
        options.GroupNameFormat = "'v'VVV";
        options.SubstituteApiVersionInUrl = true;
    });
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();
builder.AddColorlyCors();
builder.AddColorlyAuthentication();
builder.Services.AddColorlyRateLimiting();
builder.Services.AddCatalogCache(builder.Configuration); // see docs/architecture/caching-strategy.md
builder.Services.AddAvatarStore(builder.Configuration);   // profile photos, see docs/architecture/user-avatar-storage.md
builder.Services.AddIdentityAdmin(builder.Configuration); // roles and account deletion through Microsoft Graph

// Flags come from the FeatureManagement section of appsettings.json; see docs/architecture/feature-flags.md.
builder.Services.AddFeatureManagement();

// Reading a code from a photo needs a Document Intelligence resource. Without one the route answers 503.
if (builder.Configuration[DocumentIntelligenceTextReader.EndpointSetting] is { Length: > 0 } ocrEndpoint)
{
    builder.Services.AddSingleton(DocumentIntelligenceTextReader.CreateClient(ocrEndpoint));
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

app.UseExceptionHandler();
app.UseCors(); // before sign-in: a browser's preflight request carries no token
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.UseMiddleware<UserProvisioningMiddleware>();

// Development only; see docs/api/openapi-tooling.md.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();            // /openapi/v1.json
    app.MapScalarApiReference(options => options.AddSignIn(app.Configuration)); // /scalar
}

app.MapHealthEndpoints();
app.MapVersionEndpoint();
app.MapEndpoints(typeof(Program).Assembly);

// Given a command such as `codegen write`, runs that JasperFx command instead of the app (see
// docs/architecture/backend-architecture.md). Only then: the command runner scans every assembly in the output folder,
// and the test host passes only options (--name=value).
if (args is [var command, ..] && !command.StartsWith('-'))
    return await app.RunJasperFxCommands(args);

await app.RunAsync();
return 0;

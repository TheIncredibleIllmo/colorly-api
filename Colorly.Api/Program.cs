using Colorly.Api.Features.System;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// The AppHost injects the connection string; see docs/architecture/dotnet-aspire.md.
builder.Services.AddHealthChecks()
    .AddSqlServer(
        services => services.GetRequiredService<IConfiguration>().GetConnectionString("ColorlyDb")
            ?? throw new InvalidOperationException("Connection string 'ColorlyDb' is not configured."),
        name: "database",
        tags: ["ready"],
        timeout: TimeSpan.FromSeconds(5));

builder.Services.AddOpenApi("v1");

var app = builder.Build();

// Development only until authentication exists; see docs/api/openapi-tooling.md.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();            // /openapi/v1.json
    app.MapScalarApiReference(); // /scalar
}

app.MapHealthEndpoints();

app.Run();

using Microsoft.AspNetCore.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);

// The AppHost injects the connection string; see docs/architecture/dotnet-aspire.md.
builder.Services.AddHealthChecks()
    .AddSqlServer(
        services => services.GetRequiredService<IConfiguration>().GetConnectionString("ColorlyDb")
            ?? throw new InvalidOperationException("Connection string 'ColorlyDb' is not configured."),
        name: "database",
        tags: ["ready"],
        timeout: TimeSpan.FromSeconds(5));

var app = builder.Build();

// Liveness calls no dependency, so a database outage does not get every instance restarted.
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });

app.Run();

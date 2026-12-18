using System.Data;
using Colorly.Core.Search;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = FunctionsApplication.CreateBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IDbConnection>(services =>
    new SqlConnection(services.GetRequiredService<IConfiguration>().GetConnectionString("ColorlyDb")));

// Imported paints are indexed for search; without Meilisearch:Url nothing is, and the API's text filter is SQL.
builder.Services.AddPaintSearch(builder.Configuration.GetSection(MeilisearchOptions.Section).Get<MeilisearchOptions>() ?? new MeilisearchOptions());

builder.Build().Run();

using System.Data;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = FunctionsApplication.CreateBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IDbConnection>(services =>
    new SqlConnection(services.GetRequiredService<IConfiguration>().GetConnectionString("ColorlyDb")));

builder.Build().Run();

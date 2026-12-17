using System.Data;
using Colorly.Core;
using JasperFx.CodeGeneration.Model;
using Microsoft.Data.SqlClient;
using Wolverine;
using Wolverine.AzureServiceBus;
using Wolverine.ErrorHandling;
using Wolverine.FluentValidation;

namespace Colorly.Api.Common.Wolverine;

public static class WolverineSetup
{
    public static void Configure(WolverineOptions options, IConfiguration configuration)
    {
        // Named explicitly so handlers are found when a test host is the entry point.
        options.ApplicationAssembly = typeof(Program).Assembly;

        options.UseFluentValidation();

        // Transient SQL errors only.
        options.Policies.OnException<SqlException>(SqlErrors.IsTransient)
            .RetryWithCooldown(TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(250));

        // The AppHost provides the connection: the emulator locally. The queues are declared there, not by the API.
        options.UseAzureServiceBus(configuration.GetConnectionString("servicebus")
                ?? throw new InvalidOperationException("Connection string 'servicebus' is not configured."))
            .SystemQueuesAreEnabled(false);
        options.PublishMessage<ImportCatalogBatch>().ToAzureServiceBusQueue(CatalogImportQueue.Name).SendInline();

        options.CodeGeneration.AlwaysUseServiceLocationFor<IDbConnection>();
    }
}

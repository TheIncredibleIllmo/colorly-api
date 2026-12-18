using System.Data;
using Colorly.Api.Common.Avatars;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.Ocr;
using Colorly.Core;
using Colorly.Core.Search;
using JasperFx.CodeGeneration;
using Microsoft.Data.SqlClient;
using Wolverine;
using Wolverine.AzureServiceBus;
using Wolverine.ErrorHandling;
using Wolverine.FluentValidation;

namespace Colorly.Api.Common.Wolverine;

public static class WolverineSetup
{
    public static void Configure(WolverineOptions options, IConfiguration configuration, IHostEnvironment environment)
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
        // Their lifetime depends on configuration (a stand-in when the service is not set up), and the generated code
        // below must not: resolved from the message's scope, they work with either registration.
        options.CodeGeneration.AlwaysUseServiceLocationFor<IPaintSearch>();
        options.CodeGeneration.AlwaysUseServiceLocationFor<IIdentityAdmin>();
        options.CodeGeneration.AlwaysUseServiceLocationFor<IAvatarStore>();
        options.CodeGeneration.AlwaysUseServiceLocationFor<ITextReader>();

        // Handler code is generated ahead of time into Internal/Generated (`dotnet run --project Colorly.Api -- codegen
        // write`) and compiled with the app, so a host starts without compiling anything. Static fails at startup if a
        // handler has no generated code; Development uses Auto, which compiles the missing code and writes it out.
        // Wolverine:TypeLoadMode overrides the choice (the integration tests use Static).
        options.CodeGeneration.TypeLoadMode = configuration.GetValue<TypeLoadMode?>("Wolverine:TypeLoadMode")
            ?? (environment.IsDevelopment() ? TypeLoadMode.Auto : TypeLoadMode.Static);
    }
}

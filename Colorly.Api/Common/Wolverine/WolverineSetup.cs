using System.Data;
using Colorly.Api.Features.Admin;
using JasperFx.CodeGeneration.Model;
using Microsoft.Data.SqlClient;
using Wolverine;
using Wolverine.ErrorHandling;
using Wolverine.FluentValidation;

namespace Colorly.Api.Common.Wolverine;

public static class WolverineSetup
{
    /// <summary>The first try plus the retries below.</summary>
    public const int MaxAttempts = 4;

    public static bool IsTransient(SqlException error) => error.Number is 40613 or 40197 or 10928 or 10929 or -2;

    public static void Configure(WolverineOptions options)
    {
        // Named explicitly so handlers are found when a test host is the entry point.
        options.ApplicationAssembly = typeof(Program).Assembly;

        options.UseFluentValidation();

        // Transient Azure SQL errors only; see docs/architecture/resiliency.md.
        options.Policies.OnException<SqlException>(IsTransient)
            .RetryWithCooldown(TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(250));

        // One batch at a time, so two batches never write the same paint at once.
        options.LocalQueueFor<ImportCatalogBatch>().Sequential();

        options.CodeGeneration.AlwaysUseServiceLocationFor<IDbConnection>();
    }
}

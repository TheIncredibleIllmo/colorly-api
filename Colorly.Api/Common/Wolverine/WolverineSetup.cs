using System.Data;
using JasperFx.CodeGeneration.Model;
using Microsoft.Data.SqlClient;
using Wolverine;
using Wolverine.ErrorHandling;
using Wolverine.FluentValidation;

namespace Colorly.Api.Common.Wolverine;

public static class WolverineSetup
{
    public static void Configure(WolverineOptions options)
    {
        // Named explicitly so handlers are found when a test host is the entry point.
        options.ApplicationAssembly = typeof(Program).Assembly;

        options.UseFluentValidation();

        // Transient Azure SQL errors only; see docs/architecture/resiliency.md.
        options.Policies.OnException<SqlException>(error => error.Number is 40613 or 40197 or 10928 or 10929 or -2)
            .RetryWithCooldown(TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(250));

        options.CodeGeneration.AlwaysUseServiceLocationFor<IDbConnection>();
    }
}

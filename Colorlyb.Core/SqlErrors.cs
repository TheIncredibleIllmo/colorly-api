using Microsoft.Data.SqlClient;

namespace Colorlyb.Core;

public static class SqlErrors
{
    /// <summary>Worth retrying: Azure SQL throttling and failover, timeouts and deadlocks. See docs/architecture/resiliency.md.</summary>
    public static bool IsTransient(SqlException error) => error.Number is 40613 or 40197 or 10928 or 10929 or 1205 or -2;
}

# Database Telemetry

Resolves pendings #7 ("DB telemetry is required. I need advice").

## Decision: Query Store + Azure SQL Insights

Chosen over building a custom Extended Events pipeline: Query Store is built into Azure SQL Database (nothing to provision beyond enabling it), automatically tracks every query's execution plan and performance history over time, and Azure SQL Insights (part of Azure Monitor) visualizes that data without any custom collection code — the best effort-to-value ratio for an MVP, and it plugs directly into the same [Azure Monitor sink](telemetry-strategy.md) already chosen for traces/metrics.

Extended Events remains available as a scalpel for one specific problem, not the default: if `sp_FindEquivalentPaints` needs microsecond-level investigation of one specific slow execution, a targeted XEvents session can be started temporarily — but that's an exception-case tool, not the always-on telemetry layer.

## What Query Store gives us specifically

- **Automatic regression detection**: if a stored procedure's execution plan changes and gets slower (a real risk once `Paints` grows past a few thousand rows and the query optimizer picks a different plan for `sp_FindEquivalentPaints`), Query Store surfaces the plan change and lets you force the previous plan without a deployment.
- **Per-query history**: average/p95 duration, CPU, logical reads, execution count — over time, not just a snapshot — directly answering "is the ΔE matching query getting slower as the catalog grows."
- **No app-side instrumentation needed**: unlike Extended Events custom sessions, Query Store requires zero code changes in the API or stored procedures — it's a database-level setting.

## Setup

```sql
-- Enabled once per database (already on by default for new Azure SQL databases,
-- explicit here for clarity/documentation)
ALTER DATABASE [ColorlybDb] SET QUERY_STORE = ON;
ALTER DATABASE [ColorlybDb] SET QUERY_STORE (
    OPERATION_MODE = READ_WRITE,
    QUERY_CAPTURE_MODE = AUTO,
    MAX_STORAGE_SIZE_MB = 1000,
    INTERVAL_LENGTH_MINUTES = 15
);
```

This becomes a repeatable Flyway migration (`R__configure_query_store.sql`) so the setting is enforced consistently across dev and prod rather than a manual per-environment step — see [migration-strategy.md](../database/migration-strategy.md).

## Azure SQL Insights

Provisioned as part of the `monitor` Terraform module ([../infrastructure/terraform-strategy.md](../infrastructure/terraform-strategy.md)) — a Log Analytics workspace with the SQL Insights solution enabled, pointed at the Azure SQL Database resource. Surfaces:
- Top N queries by duration/CPU/execution count, sourced directly from Query Store.
- Wait-statistics breakdown (what the database is actually spending time on — locking, I/O, CPU).
- Connection pool and DTU/vCore utilization, which matters directly for the "sub-200ms color match" performance target in the main MVP doc, since a query queuing behind resource contention is a different problem than a slow query plan.

## The specific query this protects

`sp_FindEquivalentPaints` (the ΔE nearest-neighbor calculation) is the one query in this system where a performance regression would be immediately user-visible on the camera color-match flow. Query Store's regression detection plus an Azure Monitor alert on that procedure's p95 duration (wired alongside the app-level alert in [telemetry-strategy.md](telemetry-strategy.md)) is the concrete tripwire for pendings #13 ("overall performance is important") as it applies to the database layer specifically.

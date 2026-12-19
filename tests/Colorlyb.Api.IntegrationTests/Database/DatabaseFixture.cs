using Colorlyb.Api.IntegrationTests.Database;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Networks;
using Microsoft.Data.SqlClient;
using Testcontainers.MsSql;
using Testcontainers.ServiceBus;

[assembly: AssemblyFixture(typeof(DatabaseFixture))]
// All tests share one database and reset it before each test, so they cannot run in parallel.
[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]

namespace Colorlyb.Api.IntegrationTests.Database;

/// <summary>
/// A throwaway SQL Server, migrated by the same Flyway version the AppHost uses, and a Service Bus emulator that
/// keeps its own data on it.
/// </summary>
public sealed class DatabaseFixture : IAsyncLifetime
{
    private const string Password = "Test_only_Passw0rd!";
    private const string AppLogin = "colorlyb_test_exec";

    private INetwork _network = null!;
    private MsSqlContainer _sql = null!;
    private IContainer _flyway = null!;
    private ServiceBusContainer _serviceBus = null!;

    /// <summary>sa: arranges data and reads tables to check results.</summary>
    public string AdminConnectionString { get; private set; } = "";

    /// <summary>A member of db_executor only, like the deployed app.</summary>
    public string AppConnectionString { get; private set; } = "";

    public string ServiceBusConnectionString => _serviceBus.GetConnectionString();

    public static string DatabaseFolder { get; } = FindDatabaseFolder();

    public async ValueTask InitializeAsync()
    {
        _network = new NetworkBuilder().Build();
        _sql = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest")
            .WithPassword(Password)
            // SQL Server takes most of the memory it sees, and a CI agent has only a few GB; this suite needs far less.
            .WithEnvironment("MSSQL_MEMORY_LIMIT_MB", "2048")
            .WithNetwork(_network)
            .WithNetworkAliases("sql")
            .Build();
        _flyway = new ContainerBuilder("flyway/flyway:13.15.0")
            .WithNetwork(_network)
            .WithResourceMapping(DirectoryPath.Of(DatabaseFolder), DirectoryPath.Of("/flyway/sql"))
            .WithEnvironment("FLYWAY_URL", "jdbc:sqlserver://sql:1433;databaseName=ColorlybDb;encrypt=true;trustServerCertificate=true")
            .WithEnvironment("FLYWAY_USER", "sa")
            .WithEnvironment("FLYWAY_PASSWORD", Password)
            .WithEntrypoint("sleep", "infinity") // keep it up so the exit code and output can be read
            .Build();
        // Flyway connects only when it migrates, so its container starts with SQL Server's.
        await Task.WhenAll(_sql.StartAsync(), _flyway.StartAsync());

        var master = new SqlConnectionStringBuilder(_sql.GetConnectionString());
        await using (var connection = new SqlConnection(master.ConnectionString))
            await connection.ExecuteAsync("CREATE DATABASE ColorlybDb");

        // The emulator keeps its data in databases of its own on the same server, so it starts while ColorlybDb migrates.
        // Running the emulator accepts Microsoft's license for it, as the AppHost does.
        _serviceBus = new ServiceBusBuilder("mcr.microsoft.com/azure-messaging/servicebus-emulator:latest")
            .WithAcceptLicenseAgreement(true)
            .WithMsSqlContainer(_network, _sql, "sql", Password)
            .WithConfig(Path.Combine(AppContext.BaseDirectory, "TestData", "servicebus-config.json"))
            .Build();
        var serviceBusStarted = _serviceBus.StartAsync();

        await MigrateAsync();

        master.InitialCatalog = "ColorlybDb";
        AdminConnectionString = master.ConnectionString;
        await using (var connection = new SqlConnection(AdminConnectionString))
            await connection.ExecuteAsync($"""
                CREATE LOGIN {AppLogin} WITH PASSWORD = '{Password}';
                CREATE USER {AppLogin} FOR LOGIN {AppLogin};
                ALTER ROLE db_executor ADD MEMBER {AppLogin};
                """);
        master.UserID = AppLogin;
        AppConnectionString = master.ConnectionString;

        await serviceBusStarted;
    }

    private async Task MigrateAsync()
    {
        var result = await _flyway.ExecAsync(["flyway", "migrate"]);
        if (result.ExitCode != 0)
            throw new InvalidOperationException($"flyway migrate failed:\n{result.Stdout}\n{result.Stderr}");
    }

    public async ValueTask DisposeAsync()
    {
        if (_serviceBus is not null) await _serviceBus.DisposeAsync();
        if (_flyway is not null) await _flyway.DisposeAsync();
        if (_sql is not null) await _sql.DisposeAsync();
        if (_network is not null) await _network.DisposeAsync();
    }

    private static string FindDatabaseFolder()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "database");
            if (Directory.Exists(Path.Combine(candidate, "migrations"))) return candidate;
        }
        throw new DirectoryNotFoundException("database/migrations not found above the test output folder.");
    }
}

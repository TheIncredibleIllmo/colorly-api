var builder = DistributedApplication.CreateBuilder(args);

// The host port is fixed so scripts/migrate.sh and the VS Code SQL Server extension can reconnect.
// SQL Server takes most of the memory it can see, and Docker Desktop's VM is small (it also runs the Service Bus
// emulator with its own SQL Server, Azurite and Meilisearch). A cap keeps the VM from running out of free memory.
var sql = builder.AddSqlServer("sql", port: 14333)
    .WithEnvironment("MSSQL_MEMORY_LIMIT_MB", "2048")
    .WithDataVolume();
var db = sql.AddDatabase("ColorlyDb");

// Flyway runs once per start, then exits.
var flyway = builder.AddContainer("flyway", "flyway/flyway", "13.15.0")
    .WithBindMount("../database", "/flyway/sql", isReadOnly: true)
    .WithEnvironment("FLYWAY_URL", "jdbc:sqlserver://sql:1433;databaseName=ColorlyDb;encrypt=true;trustServerCertificate=true")
    .WithEnvironment("FLYWAY_USER", "sa")
    .WithEnvironment("FLYWAY_IGNORE_MIGRATION_PATTERNS", "repeatable:missing") // a procedure's file may be removed
    .WithEnvironment("FLYWAY_PASSWORD", sql.Resource.PasswordParameter)
    .WithArgs("migrate")
    .WaitFor(db);

// Both are emulators: nothing here needs Azure. Storage is what the Functions host keeps its own state in.
var serviceBus = builder.AddAzureServiceBus("servicebus").RunAsEmulator();
serviceBus.AddServiceBusQueue("catalog-import").WithProperties(queue => queue.MaxDeliveryCount = 10);
// A data volume keeps the uploaded profile photos and brand logos across restarts, like the SQL Server volume keeps the
// rows that point at them. Without it each start made an empty Azurite and every uploaded picture came back as a broken link.
var storage = builder.AddAzureStorage("storage").RunAsEmulator(azurite => azurite.WithDataVolume());
// Profile photos. The API creates the "avatars" container on the first upload.
var avatars = storage.AddBlobs("avatars");

// Typo-tolerant paint search. SQL Server stays the source of truth: if this container is down or empty the API
// falls back to its SQL text filter, and `POST /api/v1/admin/search/reindex` (or the API's start-up) refills it.
// The master key is generated once and kept in the AppHost's user secrets, so no key is committed.
var searchKey = builder.AddParameter("meilisearch-master-key",
    new GenerateParameterDefault { MinLength = 32, Special = false }, secret: true, persist: true);
var search = builder.AddContainer("meilisearch", "getmeili/meilisearch", "v1.11")
    .WithHttpEndpoint(targetPort: 7700, name: "http")
    .WithVolume("colorly-meilisearch-data", "/meili_data")
    .WithEnvironment("MEILI_MASTER_KEY", searchKey)
    .WithEnvironment("MEILI_NO_ANALYTICS", "true")
    .WithHttpHealthCheck("/health", endpointName: "http");

// Needs Azure Functions Core Tools (`func`) on the PATH.
builder.AddAzureFunctionsProject<Projects.Colorly_Functions>("functions")
    .WithHostStorage(storage)
    .WithReference(db)
    .WithReference(serviceBus)
    .WithEnvironment("Meilisearch__Url", search.GetEndpoint("http"))
    .WithEnvironment("Meilisearch__MasterKey", searchKey)
    .WaitFor(serviceBus)
    .WaitFor(search)
    .WaitForCompletion(flyway);

// The API starts after the migrations; the dashboard shows it healthy once it reaches the database.
builder.AddProject<Projects.Colorly_Api>("api")
    .WithReference(db)
    .WithReference(avatars)
    .WaitFor(storage)
    .WithReference(serviceBus)
    .WithEnvironment("Meilisearch__Url", search.GetEndpoint("http"))
    .WithEnvironment("Meilisearch__MasterKey", searchKey)
    .WaitFor(serviceBus)
    .WaitFor(search)
    .WaitForCompletion(flyway)
    .WithHttpHealthCheck("/health/ready")
    .WithUrlForEndpoint("http", url =>
    {
        url.Url = "/scalar";
        url.DisplayText = "Scalar";
    });

builder.Build().Run();

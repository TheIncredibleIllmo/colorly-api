var builder = DistributedApplication.CreateBuilder(args);

// The host port is fixed so scripts/migrate.sh and the VS Code SQL Server extension can reconnect.
var sql = builder.AddSqlServer("sql", port: 14333)
    .WithDataVolume();
var db = sql.AddDatabase("ColorlyDb");

// Flyway runs once per start, then exits.
var flyway = builder.AddContainer("flyway", "flyway/flyway", "13.15.0")
    .WithBindMount("../database", "/flyway/sql", isReadOnly: true)
    .WithEnvironment("FLYWAY_URL", "jdbc:sqlserver://sql:1433;databaseName=ColorlyDb;encrypt=true;trustServerCertificate=true")
    .WithEnvironment("FLYWAY_USER", "sa")
    .WithEnvironment("FLYWAY_PASSWORD", sql.Resource.PasswordParameter)
    .WithArgs("migrate")
    .WaitFor(db);

// Both are emulators: nothing here needs Azure. Storage is what the Functions host keeps its own state in.
var serviceBus = builder.AddAzureServiceBus("servicebus").RunAsEmulator();
serviceBus.AddServiceBusQueue("catalog-import").WithProperties(queue => queue.MaxDeliveryCount = 10);
var storage = builder.AddAzureStorage("storage").RunAsEmulator();

// Needs Azure Functions Core Tools (`func`) on the PATH.
builder.AddAzureFunctionsProject<Projects.Colorly_Functions>("functions")
    .WithHostStorage(storage)
    .WithReference(db)
    .WithReference(serviceBus)
    .WaitFor(serviceBus)
    .WaitForCompletion(flyway);

// The API starts after the migrations; the dashboard shows it healthy once it reaches the database.
builder.AddProject<Projects.Colorly_Api>("api")
    .WithReference(db)
    .WithReference(serviceBus)
    .WaitFor(serviceBus)
    .WaitForCompletion(flyway)
    .WithHttpHealthCheck("/health/ready")
    .WithUrlForEndpoint("http", url =>
    {
        url.Url = "/scalar";
        url.DisplayText = "Scalar";
    });

builder.Build().Run();

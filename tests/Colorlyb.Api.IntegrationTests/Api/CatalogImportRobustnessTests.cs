using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using Azure.Messaging.ServiceBus;
using Colorlyb.Api.Features.Admin;
using Colorlyb.Api.IntegrationTests.Database;
using Colorlyb.Core;
using Colorlyb.Core.Search;
using Colorlyb.Functions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;

namespace Colorlyb.Api.IntegrationTests.Api;

/// <summary>
/// What happens around a catalog import when things go wrong: the API restarts, SQL Server has a transient failure, or
/// a message can never be processed. See docs/architecture/messaging.md ("Open items").
/// </summary>
public sealed class CatalogImportRobustnessTests(DatabaseFixture database) : DatabaseTest(database)
{
    private const string Csv = "brand,name,brandCode,rgbR,rgbG,rgbB\nCitadel,Red,1,200,20,20\nVallejo,White,70.951,255,255,255\n";

    private readonly DatabaseFixture _database = database;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await DrainAsync(); // anything an earlier test left on the queue
    }

    private async Task<int> StartImportAsync()
    {
        await using var api = ApiFactory.Create(_database.AppConnectionString, serviceBus: _database.ServiceBusConnectionString);
        using var admin = api.CreateClient().SignInAsAdmin();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(Csv));
        using var response = await admin.PostAsync("/api/v1/admin/paints/imports", new MultipartFormDataContent { { file, "file", "paints.csv" } }, Ct);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CatalogImportStarted>(Ct))!.ImportId;
    }

    private async Task<CatalogImportDto> GetImportAsync(int importId)
    {
        await using var api = ApiFactory.Create(_database.AppConnectionString, serviceBus: _database.ServiceBusConnectionString);
        using var admin = api.CreateClient().SignInAsAdmin();
        return (await admin.GetFromJsonAsync<CatalogImportDto>($"/api/v1/admin/paints/imports/{importId}", Ct))!;
    }

    private static Task RunAsync(ServiceBusReceivedMessage message, string connectionString)
    {
        var function = new ImportCatalogBatchFunction(
            new SqlConnection(connectionString), new NoPaintSearch(), TimeProvider.System, NullLogger<ImportCatalogBatchFunction>.Instance);
        return function.Run(message, Ct);
    }

    private async Task<ServiceBusReceivedMessage> ReceiveOneAsync()
    {
        await using var bus = new ServiceBusClient(_database.ServiceBusConnectionString);
        await using var receiver = bus.CreateReceiver(CatalogImportQueue.Name);
        var message = await receiver.ReceiveMessageAsync(TimeSpan.FromSeconds(5), Ct);
        Assert.NotNull(message);
        await receiver.CompleteMessageAsync(message, Ct);
        return message;
    }

    private async Task DrainAsync()
    {
        await using var bus = new ServiceBusClient(_database.ServiceBusConnectionString);
        foreach (var options in new[] { new ServiceBusReceiverOptions(), new ServiceBusReceiverOptions { SubQueue = SubQueue.DeadLetter } })
        {
            await using var receiver = bus.CreateReceiver(CatalogImportQueue.Name, options);
            while (await receiver.ReceiveMessageAsync(TimeSpan.FromMilliseconds(500), Ct) is { } message)
                await receiver.CompleteMessageAsync(message, Ct);
        }
    }

    /// <summary>The function's view of the same message on its tenth (last) delivery.</summary>
    private static ServiceBusReceivedMessage LastDelivery(ServiceBusReceivedMessage message) =>
        ServiceBusModelFactory.ServiceBusReceivedMessage(body: message.Body, deliveryCount: CatalogImportQueue.MaxDeliveries);

    /// <summary>
    /// Holds an exclusive lock on Paints, so the importer's writes wait and, with a 1-second command timeout, fail with
    /// SQL error -2: the same transient error an overloaded Azure SQL gives.
    /// </summary>
    private async Task<IAsyncDisposable> LockPaintsAsync()
    {
        var connection = new SqlConnection(_database.AdminConnectionString);
        await connection.OpenAsync(Ct);
        var transaction = connection.BeginTransaction();
        await connection.ExecuteAsync("SELECT TOP 0 * FROM Paints WITH (TABLOCKX, HOLDLOCK)", transaction: transaction);
        return new Lock(connection, transaction);
    }

    private sealed class Lock(SqlConnection connection, SqlTransaction transaction) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await transaction.RollbackAsync();
            await connection.DisposeAsync();
        }
    }

    private string ShortTimeout => new SqlConnectionStringBuilder(_database.AppConnectionString) { CommandTimeout = 1, Pooling = false }.ConnectionString;

    [Fact]
    public async Task An_import_finishes_after_the_API_that_took_it_is_gone()
    {
        // The API sends every batch before it answers 202, so a restart after that loses nothing.
        var importId = await StartImportAsync(); // that API instance is disposed here

        await RunAsync(await ReceiveOneAsync(), _database.AppConnectionString);

        var import = await GetImportAsync(importId); // a new API instance
        Assert.Equal(("Completed", 2, 0), (import.Status, import.Succeeded, import.Failed));
        Assert.Equal(2, Count("Paints"));
    }

    [Fact]
    public async Task A_queued_batch_carries_the_trace_of_the_upload_that_queued_it()
    {
        // The Functions host continues this trace, so the upload and the import show as one in the Aspire dashboard.
        await StartImportAsync();

        var message = await ReceiveOneAsync();

        Assert.True(message.ApplicationProperties.TryGetValue("Diagnostic-Id", out var traceParent), "no trace context on the message");
        Assert.True(ActivityContext.TryParse((string)traceParent, null, out var context), $"not a W3C trace context: {traceParent}");
        Assert.NotEqual(default, context.TraceId);
    }

    [Fact]
    public async Task A_transient_SQL_error_hands_the_batch_back_for_redelivery_and_the_redelivery_imports_it()
    {
        var importId = await StartImportAsync();
        var message = await ReceiveOneAsync();

        await using (await LockPaintsAsync())
        {
            var error = await Assert.ThrowsAsync<SqlException>(() => RunAsync(message, ShortTimeout));
            Assert.True(SqlErrors.IsTransient(error), $"SQL error {error.Number} should count as transient");
        }

        Assert.Equal("Processing", (await GetImportAsync(importId)).Status); // nothing recorded: Service Bus redelivers it
        await RunAsync(message, _database.AppConnectionString); // the redelivery

        var import = await GetImportAsync(importId);
        Assert.Equal(("Completed", 2, 0), (import.Status, import.Succeeded, import.Failed));
    }

    [Fact]
    public async Task On_the_last_delivery_a_transient_error_fails_only_its_rows_and_the_import_completes()
    {
        var importId = await StartImportAsync();
        var message = LastDelivery(await ReceiveOneAsync());

        await using (await LockPaintsAsync())
            await RunAsync(message, ShortTimeout); // does not throw: there would be no further delivery

        var import = await GetImportAsync(importId);
        Assert.Equal(("Completed", 0, 2), (import.Status, import.Succeeded, import.Failed));
        Assert.All(import.Errors, error => Assert.Equal("Not imported because of an unexpected error.", error.Error));
        Assert.Equal(0, Count("Paints"));
    }

    [Fact]
    public async Task A_message_that_always_fails_is_dead_lettered_after_the_last_delivery()
    {
        await using var bus = new ServiceBusClient(_database.ServiceBusConnectionString);
        await using (var sender = bus.CreateSender(CatalogImportQueue.Name))
            await sender.SendMessageAsync(new ServiceBusMessage("not a batch") { ContentType = "application/json" }, Ct);

        // What the Functions host does: a delivery whose function throws is abandoned and comes back.
        await using var receiver = bus.CreateReceiver(CatalogImportQueue.Name);
        var deliveries = 0;
        while (await receiver.ReceiveMessageAsync(TimeSpan.FromSeconds(2), Ct) is { } message)
        {
            deliveries++;
            await Assert.ThrowsAnyAsync<Exception>(() => RunAsync(message, _database.AppConnectionString));
            await receiver.AbandonMessageAsync(message, cancellationToken: Ct);
        }

        await using var deadLetters = bus.CreateReceiver(CatalogImportQueue.Name, new ServiceBusReceiverOptions { SubQueue = SubQueue.DeadLetter });
        var dead = await deadLetters.ReceiveMessageAsync(TimeSpan.FromSeconds(5), Ct);
        Assert.Equal(CatalogImportQueue.MaxDeliveries, deliveries);
        Assert.NotNull(dead);
        Assert.Equal("not a batch", dead.Body.ToString());
        await deadLetters.CompleteMessageAsync(dead, Ct);
    }
}

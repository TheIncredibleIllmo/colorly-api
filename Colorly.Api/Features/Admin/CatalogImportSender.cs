using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Colorly.Api.Common.Messaging;
using Colorly.Core;

namespace Colorly.Api.Features.Admin;

/// <summary>
/// Puts an import's batches on the catalog-import queue, where Colorly.Functions reads them. The body is the batch as
/// JSON, which the function reads with the same options. See docs/architecture/messaging.md.
/// </summary>
public sealed class CatalogImportSender(ServiceBusClient client) : IAsyncDisposable
{
    private readonly ServiceBusSender _sender = client.CreateSender(CatalogImportQueue.Name);

    /// <summary>Sends every batch, as few round trips as the message size limit allows. Returns once all are queued.</summary>
    public async Task SendAsync(IEnumerable<ImportCatalogBatch> batches, CancellationToken ct)
    {
        var pending = await _sender.CreateMessageBatchAsync(ct);
        try
        {
            foreach (var batch in batches)
            {
                var message = ToMessage(batch);
                if (pending.TryAddMessage(message))
                    continue;

                if (pending.Count == 0)
                    throw new InvalidOperationException($"Import {batch.ImportId}: one batch is larger than a Service Bus message.");

                await _sender.SendMessagesAsync(pending, ct);
                pending.Dispose();
                pending = await _sender.CreateMessageBatchAsync(ct);
                if (!pending.TryAddMessage(message))
                    throw new InvalidOperationException($"Import {batch.ImportId}: one batch is larger than a Service Bus message.");
            }

            if (pending.Count > 0)
                await _sender.SendMessagesAsync(pending, ct);
        }
        finally
        {
            pending.Dispose();
        }
    }

    private static ServiceBusMessage ToMessage(ImportCatalogBatch batch) =>
        new(BinaryData.FromObjectAsJson(batch, JsonSerializerOptions.Web))
        {
            ContentType = "application/json",
            Subject = nameof(ImportCatalogBatch),
        };

    public ValueTask DisposeAsync() => _sender.DisposeAsync();
}

public static class CatalogImportSenderSetup
{
    /// <summary>The AppHost provides the connection string: the emulator locally. The queue is declared there, not here.</summary>
    public static IServiceCollection AddCatalogImportSender(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ServiceBusConnection.ConnectionName)
            ?? throw new InvalidOperationException("Connection string 'servicebus' is not configured.");
        services.AddSingleton(_ => ServiceBusConnection.CreateClient(connectionString));
        services.AddSingleton<CatalogImportSender>();
        return services;
    }
}

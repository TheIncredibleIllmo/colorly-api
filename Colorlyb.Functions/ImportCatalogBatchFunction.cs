using System.Data;
using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Colorlyb.Core;
using Colorlyb.Core.Search;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace Colorlyb.Functions;

/// <summary>Consumes the catalog-import queue. A thrown exception sends the message back to be redelivered.</summary>
public sealed class ImportCatalogBatchFunction(IDbConnection db, IPaintSearch search, TimeProvider time, ILogger<ImportCatalogBatchFunction> logger)
{
    [Function(nameof(ImportCatalogBatchFunction))]
    public Task Run(
        [ServiceBusTrigger(CatalogImportQueue.Name, Connection = "servicebus")] ServiceBusReceivedMessage message,
        CancellationToken ct)
    {
        var batch = message.Body.ToObjectFromJson<ImportCatalogBatch>(JsonSerializerOptions.Web)!;
        var lastAttempt = message.DeliveryCount >= CatalogImportQueue.MaxDeliveries;

        return CatalogImporter.ImportAsync(batch, lastAttempt, db, search, time, logger, ct);
    }
}

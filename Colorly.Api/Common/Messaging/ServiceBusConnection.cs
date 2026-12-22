using Azure.Identity;
using Azure.Messaging.ServiceBus;

namespace Colorly.Api.Common.Messaging;

/// <summary>
/// Connects to Azure Service Bus using either a connection string (local emulator / tests) or a fully qualified namespace
/// with the app's Managed Identity (Azure dev and prod).
/// </summary>
public static class ServiceBusConnection
{
    public const string ConnectionName = "servicebus";

    /// <summary>True when the setting is a connection string (contains key=value pairs), false when it is a namespace host name.</summary>
    public static bool IsConnectionString(string value) => value.Contains('=');

    public static ServiceBusClient CreateClient(string value) =>
        IsConnectionString(value)
            ? new ServiceBusClient(value)
            : new ServiceBusClient(value, new DefaultAzureCredential());
}

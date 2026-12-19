using Colorlyb.Api.IntegrationTests.Api;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

[assembly: AssemblyFixture(typeof(MeilisearchFixture))]

namespace Colorlyb.Api.IntegrationTests.Api;

/// <summary>A throwaway Meilisearch, the same version the AppHost runs. Tests empty its index themselves.</summary>
public sealed class MeilisearchFixture : IAsyncLifetime
{
    public const string MasterKey = "test-only-master-key-0123456789";
    private const int Port = 7700;

    private IContainer _container = null!;

    public string Url => $"http://{_container.Hostname}:{_container.GetMappedPublicPort(Port)}";

    public async ValueTask InitializeAsync()
    {
        _container = new ContainerBuilder("getmeili/meilisearch:v1.11")
            .WithPortBinding(Port, true)
            .WithEnvironment("MEILI_MASTER_KEY", MasterKey)
            .WithEnvironment("MEILI_NO_ANALYTICS", "true")
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request => request.ForPort(Port).ForPath("/health")))
            .Build();
        await _container.StartAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
            await _container.DisposeAsync();
    }
}

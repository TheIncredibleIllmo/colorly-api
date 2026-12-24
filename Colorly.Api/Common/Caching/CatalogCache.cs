using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Options;

namespace Colorly.Api.Common.Caching;

public sealed class CatalogCacheOptions
{
    public const string Section = "Caching";

    /// <summary>How long a catalog read stays in the server cache. A catalog edit through the API clears it sooner.</summary>
    public int CatalogTtlSeconds { get; init; } = 300;

    /// <summary>How long a browser or CDN may reuse an anonymous catalog response without asking again.</summary>
    public int BrowserSeconds { get; init; } = 60;
}

/// <summary>
/// The server-side cache for catalog reads that are the same for everyone: brands, categories and pages of paints.
/// Never put anything per-user in it. See docs/architecture/caching-strategy.md.
/// </summary>
public interface ICatalogCache
{
    /// <summary>
    /// The cached value for the key, or what <paramref name="load"/> returns. A loaded value that
    /// <paramref name="shouldCache"/> rejects is returned but not kept, so keys that lead nowhere (an empty page for a
    /// made-up category) cannot fill the cache.
    /// A load always runs to its end, even when the caller has given up: otherwise a slow first read is thrown away each time
    /// the app stops waiting, and "try again" starts from nothing. The database's command timeout still limits it.
    /// </summary>
    ValueTask<T> GetOrCreateAsync<T>(string key, Func<CancellationToken, ValueTask<T>> load, Func<T, bool> shouldCache);

    /// <summary>Drops every cached catalog read; called after the catalog is edited.</summary>
    ValueTask InvalidateAsync(CancellationToken ct);
}

internal sealed class HybridCatalogCache(HybridCache cache, IOptions<CatalogCacheOptions> options, ILogger<HybridCatalogCache> log)
    : ICatalogCache
{
    private const string Tag = "catalog";
    private static readonly string[] Tags = [Tag];

    private sealed class NotCached : Exception;

    public async ValueTask<T> GetOrCreateAsync<T>(
        string key, Func<CancellationToken, ValueTask<T>> load, Func<T, bool> shouldCache)
    {
        var ttl = TimeSpan.FromSeconds(options.Value.CatalogTtlSeconds);
        var entry = new HybridCacheEntryOptions { Expiration = ttl, LocalCacheExpiration = ttl };
        Exception? loadFailed = null;
        T? rejected = default;
        var wasRejected = false;
        try
        {
            return await cache.GetOrCreateAsync(key, async _ =>
            {
                try
                {
                    var value = await load(CancellationToken.None);
                    if (shouldCache(value))
                        return value;

                    // HybridCache keeps nothing when the factory throws; the value goes back to the caller below.
                    (rejected, wasRejected) = (value, true);
                    throw new NotCached();
                }
                catch (Exception e)
                {
                    loadFailed = e;
                    throw;
                }
            }, entry, Tags, cancellationToken: CancellationToken.None);
        }
        catch (NotCached) when (wasRejected)
        {
            return rejected!;
        }
        catch (Exception e) when (loadFailed is null)
        {
            // The cache itself failed (say Redis is down), not the database: read the database directly.
            log.LogWarning(e, "The catalog cache failed for {Key}; reading the database instead", key);
            return await load(CancellationToken.None);
        }
    }

    public async ValueTask InvalidateAsync(CancellationToken ct)
    {
        try { await cache.RemoveByTagAsync(Tag, ct); }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            log.LogWarning(e, "The catalog cache could not be cleared; entries expire on their own");
        }
    }
}

public static class CatalogCacheSetup
{
    public static IServiceCollection AddCatalogCache(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<CatalogCacheOptions>(configuration.GetSection(CatalogCacheOptions.Section));
        // In memory per instance. HybridCache also uses an IDistributedCache (Redis) if one is registered.
        services.AddHybridCache(options => options.MaximumPayloadBytes = 16 * 1024 * 1024); // the catalog's colors are one entry
        services.AddSingleton<ICatalogCache, HybridCatalogCache>();
        return services;
    }
}

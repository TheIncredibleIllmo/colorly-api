using Colorly.Api.Common.Caching;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Colorly.Api.Tests.Common;

public class CatalogCacheTests
{
    private static ICatalogCache Cache() => new ServiceCollection()
        .AddLogging()
        .AddCatalogCache(new ConfigurationBuilder().Build())
        .BuildServiceProvider()
        .GetRequiredService<ICatalogCache>();

    [Fact]
    public async Task A_load_cannot_be_cancelled_so_a_slow_first_read_is_kept_for_the_next_caller()
    {
        var cache = Cache();
        var loads = 0;
        ValueTask<string> Load(CancellationToken ct)
        {
            Assert.False(ct.CanBeCanceled);
            loads++;
            return ValueTask.FromResult("page");
        }

        Assert.Equal("page", await cache.GetOrCreateAsync("key", Load, _ => true));
        Assert.Equal("page", await cache.GetOrCreateAsync("key", Load, _ => true));
        Assert.Equal(1, loads);
    }

    [Fact]
    public async Task A_value_that_is_not_worth_keeping_is_returned_and_loaded_again()
    {
        var cache = Cache();
        var loads = 0;

        for (var i = 0; i < 2; i++)
            Assert.Equal("", await cache.GetOrCreateAsync("empty", _ => { loads++; return ValueTask.FromResult(""); }, value => value.Length > 0));

        Assert.Equal(2, loads);
    }
}

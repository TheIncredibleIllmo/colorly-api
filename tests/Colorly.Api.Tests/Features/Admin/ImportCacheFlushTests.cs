using Colorly.Api.Features.Admin;

namespace Colorly.Api.Tests.Features.Admin;

public sealed class ImportCacheFlushTests
{
    [Theory]
    [InlineData("Processing")]
    [InlineData("Cancelling")]
    public void A_running_import_does_not_clear_the_cache(string status) =>
        Assert.False(new ImportCacheFlush().ShouldFlush(1, status));

    [Theory]
    [InlineData("Completed")]
    [InlineData("Cancelled")]
    public void A_finished_import_clears_the_cache_once(string status)
    {
        var flush = new ImportCacheFlush();

        Assert.True(flush.ShouldFlush(1, status));
        Assert.False(flush.ShouldFlush(1, status));
    }

    [Fact]
    public void Each_import_clears_the_cache_on_its_own()
    {
        var flush = new ImportCacheFlush();

        Assert.True(flush.ShouldFlush(1, "Completed"));
        Assert.True(flush.ShouldFlush(2, "Completed"));
    }

    [Fact]
    public void An_import_seen_running_first_still_clears_when_it_finishes()
    {
        var flush = new ImportCacheFlush();

        Assert.False(flush.ShouldFlush(1, "Processing"));
        Assert.True(flush.ShouldFlush(1, "Completed"));
    }
}

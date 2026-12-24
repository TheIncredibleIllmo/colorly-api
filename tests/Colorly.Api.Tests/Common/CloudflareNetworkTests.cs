using System.Net;
using Colorly.Api.Common.Hosting;

namespace Colorly.Api.Tests.Common;

public sealed class CloudflareNetworkTests
{
    [Theory]
    [InlineData("172.68.1.1", "203.0.113.9", "203.0.113.9")]          // through Cloudflare
    [InlineData("::ffff:172.68.1.1", "203.0.113.9", "203.0.113.9")]   // the same address, as a dual-stack socket gives it
    [InlineData("2606:4700::1", "2001:db8::5", "2001:db8::5")]
    [InlineData("198.51.100.7", "203.0.113.9", "198.51.100.7")]       // not Cloudflare: the header is not believed
    [InlineData("172.68.1.1", null, "172.68.1.1")]
    [InlineData("172.68.1.1", "not an address", "172.68.1.1")]
    public void The_header_counts_only_when_Cloudflare_sent_it(string from, string? header, string visitor) =>
        Assert.Equal(IPAddress.Parse(visitor), CloudflareNetwork.VisitorAddress(IPAddress.Parse(from), header));

    [Fact]
    public void No_address_stays_unknown() => Assert.Null(CloudflareNetwork.VisitorAddress(null, "203.0.113.9"));
}

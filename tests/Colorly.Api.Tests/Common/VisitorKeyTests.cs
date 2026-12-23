using System.Net;
using Colorly.Api.Common.Hosting;

namespace Colorly.Api.Tests.Common;

public sealed class VisitorKeyTests
{
    [Theory]
    [InlineData("203.0.113.9", "203.0.113.9")]
    [InlineData("::ffff:203.0.113.9", "203.0.113.9")]
    [InlineData("2001:db8:1:2:3:4:5:6", "2001:db8:1:2::/64")]
    [InlineData("2001:db8:1:2:ffff::1", "2001:db8:1:2::/64")]
    public void One_visitor_is_one_key(string address, string key) =>
        Assert.Equal(key, AzureHosting.VisitorKey(IPAddress.Parse(address)));

    [Fact]
    public void A_missing_address_still_has_a_key() => Assert.Equal("unknown", AzureHosting.VisitorKey(null));
}

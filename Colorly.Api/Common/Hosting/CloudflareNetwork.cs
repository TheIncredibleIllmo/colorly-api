using System.Net;

namespace Colorly.Api.Common.Hosting;

/// <summary>
/// Cloudflare stands in front of the site, so a request comes from one of its addresses and names the visitor in a header.
/// Anyone can send that header, so it only counts when the request does come from Cloudflare.
/// </summary>
public static class CloudflareNetwork
{
    public const string VisitorHeader = "CF-Connecting-IP";

    // https://www.cloudflare.com/ips/ (read 2026-12-24; it rarely changes). Terraform has the same list for the apps' firewall:
    // infra/terraform/environments/dev/cloudflare.tf.
    private static readonly IPNetwork[] Ranges =
    [
        .. new[]
        {
            "173.245.48.0/20", "103.21.244.0/22", "103.22.200.0/22", "103.31.4.0/22", "141.101.64.0/18", "108.162.192.0/18",
            "190.93.240.0/20", "188.114.96.0/20", "197.234.240.0/22", "198.41.128.0/17", "162.158.0.0/15", "104.16.0.0/13",
            "104.24.0.0/14", "172.64.0.0/13", "131.0.72.0/22",
            "2400:cb00::/32", "2606:4700::/32", "2803:f800::/32", "2405:b500::/32", "2405:8100::/32", "2a06:98c0::/29", "2c0f:f248::/32"
        }.Select(range => IPNetwork.Parse(range))
    ];

    /// <summary>The address in Cloudflare's header when the request came through it, otherwise the address it came from.</summary>
    public static IPAddress? VisitorAddress(IPAddress? from, string? header)
    {
        if (from is null)
            return null;

        var plain = from.IsIPv4MappedToIPv6 ? from.MapToIPv4() : from;
        return Array.Exists(Ranges, range => range.Contains(plain)) && IPAddress.TryParse(header, out var visitor) ? visitor : from;
    }
}

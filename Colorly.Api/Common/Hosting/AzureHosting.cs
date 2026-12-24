using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace Colorly.Api.Common.Hosting;

/// <summary>What the API does differently on Azure App Service than on a laptop.</summary>
public static class AzureHosting
{
    /// <summary>App Service sets these variables itself, so this cannot be forgotten or mistyped like the environment name.</summary>
    public static bool IsHostedInAzure(this IConfiguration configuration) =>
        !string.IsNullOrEmpty(configuration["WEBSITE_SITE_NAME"]) || !string.IsNullOrEmpty(configuration["IDENTITY_ENDPOINT"]);

    /// <summary>
    /// App Service passes requests on, so the connection's own address is its front end's. It appends the visitor's address as
    /// the last X-Forwarded-For entry: only that one is read (ForwardLimit 1), because a visitor can write the ones before it.
    /// </summary>
    public static void UseVisitorAddress(this WebApplication app)
    {
        if (!app.Configuration.IsHostedInAzure())
            return;

        var options = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor, ForwardLimit = 1 };
        // The front end's address is not fixed, and nothing can reach the app without passing through it.
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
        app.UseForwardedHeaders(options);

        // With Cloudflare in front, that entry is Cloudflare's own address and the visitor's is in its header.
        app.Use((context, next) =>
        {
            context.Connection.RemoteIpAddress = CloudflareNetwork.VisitorAddress(
                context.Connection.RemoteIpAddress, context.Request.Headers[CloudflareNetwork.VisitorHeader]);
            return next(context);
        });
    }

    /// <summary>The visitor's address as one key; an IPv6 visitor owns a whole /64 network, so that network is the key.</summary>
    public static string VisitorKey(IPAddress? address)
    {
        if (address is null)
            return "unknown";
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();
        if (address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetworkV6)
            return address.ToString();

        var bytes = address.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return new IPAddress(bytes) + "/64";
    }
}

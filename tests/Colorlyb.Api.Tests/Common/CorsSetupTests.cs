using Colorlyb.Api.Common.Cors;
using Microsoft.Extensions.Configuration;

namespace Colorlyb.Api.Tests.Common;

public class CorsSetupTests
{
    private static IConfiguration Config(params string[] origins) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(origins.Select((origin, i) => KeyValuePair.Create<string, string?>($"{CorsSetup.Section}:{i}", origin)))
            .Build();

    [Fact]
    public void Development_always_allows_the_local_web_app_with_its_port() =>
        Assert.Equal(["http://localhost:3000"], CorsSetup.AllowedOrigins(Config(), isDevelopment: true));

    [Fact]
    public void Outside_Development_only_the_configured_origins_are_allowed() =>
        Assert.Equal(["https://www.example.com"], CorsSetup.AllowedOrigins(Config("https://www.example.com"), isDevelopment: false));

    [Fact]
    public void Nothing_is_allowed_when_nothing_is_configured_outside_Development() =>
        Assert.Empty(CorsSetup.AllowedOrigins(Config(), isDevelopment: false));

    [Fact]
    public void Configured_origins_are_added_to_the_local_one_without_repeats() =>
        Assert.Equal(
            ["https://dev.example.com", "http://localhost:3000"],
            CorsSetup.AllowedOrigins(Config("https://dev.example.com", "http://localhost:3000"), isDevelopment: true));

    [Fact]
    public void Another_local_port_can_be_added()
    {
        var origins = CorsSetup.AllowedOrigins(Config("http://localhost:3001"), isDevelopment: true);

        Assert.Contains("http://localhost:3001", origins);
        Assert.Contains("http://localhost:3000", origins);
    }

    [Theory]
    [InlineData("*")]
    [InlineData("https://*.example.com")]
    [InlineData("https://www.example.com/")]  // trailing slash
    [InlineData("https://www.example.com/app")]
    [InlineData("www.example.com")]           // no scheme
    [InlineData("ftp://www.example.com")]
    public void An_origin_that_is_not_scheme_host_and_port_alone_is_refused(string origin) =>
        Assert.Throws<InvalidOperationException>(() => CorsSetup.AllowedOrigins(Config(origin), isDevelopment: false));
}

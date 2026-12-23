using Colorly.ServiceDefaults;
using Microsoft.Extensions.Configuration;

namespace Colorly.Api.Tests.Common;

public class TelemetrySetupTests
{
    private static IConfiguration Settings(string? connectionString) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(connectionString is null ? [] : [new(TelemetrySetup.AppInsightsSetting, connectionString)])
            .Build();

    [Fact]
    public void Application_Insights_is_off_when_the_setting_is_missing() =>
        Assert.False(TelemetrySetup.HasAppInsights(Settings(null)));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Application_Insights_is_off_when_the_setting_is_blank(string value) =>
        Assert.False(TelemetrySetup.HasAppInsights(Settings(value)));

    [Fact]
    public void Application_Insights_is_on_when_the_setting_has_a_value() =>
        Assert.True(TelemetrySetup.HasAppInsights(Settings("InstrumentationKey=00000000-0000-0000-0000-000000000000")));
}

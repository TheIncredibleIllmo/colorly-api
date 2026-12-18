using System.Net;
using System.Net.Http.Json;
using Colorly.Api.Features.FeatureFlags;

namespace Colorly.Api.IntegrationTests.Api;

public sealed class FeatureFlagsTests
{
    private const string Route = "/api/v1/feature-flags";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<Dictionary<string, bool>> GetAsync(IReadOnlyDictionary<string, string>? settings = null)
    {
        await using var api = ApiFactory.Create(environment: "Production", settings: settings); // no database: flags need none
        using var anonymous = api.CreateClient();
        return (await anonymous.GetFromJsonAsync<Dictionary<string, bool>>(Route, Ct))!;
    }

    [Fact]
    public async Task Anyone_can_read_every_known_flag_by_its_dotted_name_and_the_shipped_values_are_as_designed()
    {
        var flags = await GetAsync();

        Assert.Equal(Flags.Names.Order(), flags.Keys.Order());
        Assert.True(flags["RecipeConversion.Enabled"]);
        Assert.False(flags["RecipeConversion.AsyncViaQueue"]);
        Assert.False(flags["Search.NewMatchAlgorithm"]);
    }

    [Fact]
    public async Task Reflects_the_configuration()
    {
        var flags = await GetAsync(new Dictionary<string, string>
        {
            ["FeatureManagement:RecipeConversion.Enabled"] = "false",
            ["FeatureManagement:Search.NewMatchAlgorithm"] = "true"
        });

        Assert.False(flags["RecipeConversion.Enabled"]);
        Assert.True(flags["Search.NewMatchAlgorithm"]);
    }

    [Fact]
    public async Task A_flag_that_is_not_known_is_never_shown_and_one_not_set_is_off()
    {
        var flags = await GetAsync(new Dictionary<string, string>
        {
            ["FeatureManagement:Internal.Experiment"] = "true",
            ["FeatureManagement:Search.NewMatchAlgorithm"] = ""
        });

        Assert.DoesNotContain("Internal.Experiment", flags.Keys);
        Assert.False(flags["Search.NewMatchAlgorithm"]);
    }
}

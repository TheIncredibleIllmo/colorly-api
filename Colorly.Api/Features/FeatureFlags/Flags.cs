namespace Colorly.Api.Features.FeatureFlags;

/// <summary>
/// The flags the web app may read, named {Domain}.{FlagName}. Add a flag here and to FeatureFlagsDto in
/// docs/api/api-contract.md together; see docs/architecture/feature-flags.md.
/// </summary>
public static class Flags
{
    public const string RecipeConversionEnabled = "RecipeConversion.Enabled";
    public const string RecipeConversionAsyncViaQueue = "RecipeConversion.AsyncViaQueue";
    public const string SearchNewMatchAlgorithm = "Search.NewMatchAlgorithm";

    public static readonly IReadOnlyList<string> Names =
        [RecipeConversionEnabled, RecipeConversionAsyncViaQueue, SearchNewMatchAlgorithm];
}

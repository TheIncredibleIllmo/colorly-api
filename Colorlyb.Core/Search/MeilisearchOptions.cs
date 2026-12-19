namespace Colorlyb.Core.Search;

/// <summary>Where the search engine is. Blank Url means search is off and SQL does the text filter.</summary>
public sealed record MeilisearchOptions
{
    public const string Section = "Meilisearch";

    public string? Url { get; init; }

    /// <summary>The master key (a secret: user secrets or Key Vault, never a committed file).</summary>
    public string? MasterKey { get; init; }

    public string Index { get; init; } = "paints";

    /// <summary>How long one call to the engine may take. A search that takes longer counts as the engine being down.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>After a failure, how long searches go straight to SQL instead of waiting on the engine again.</summary>
    public TimeSpan RetryAfter { get; init; } = TimeSpan.FromSeconds(30);

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Url);
}

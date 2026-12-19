namespace Colorlyb.Core.Search;

/// <summary>What a text search is asked: the words, and the filters worth applying inside the engine so a broad word cannot crowd out the paints that matter.</summary>
public sealed record PaintSearchRequest(string Text, int? BrandId = null, string? Brand = null, string? Category = null);

/// <summary>
/// Typo-tolerant text search over the paint catalog (docs/architecture/search-strategy.md). SQL Server stays the source
/// of truth; the index is derived from it and can always be rebuilt. Nothing here may stop the app from working: when
/// the engine is off, down or empty the callers use the plain SQL LIKE they always had.
/// </summary>
public interface IPaintSearch
{
    /// <summary>false when no search engine is configured: nothing is indexed and <see cref="FindAsync"/> always answers null.</summary>
    bool IsEnabled { get; }

    /// <returns>The ids of the paints that match, best first, or null when the engine cannot answer (not configured, or down).</returns>
    Task<IReadOnlyList<int>?> FindAsync(PaintSearchRequest request, CancellationToken ct);

    /// <summary>
    /// Brings the index in line with the database for these paints: adds or updates the ones that are active, removes the
    /// others. Never throws (except when cancelled): the write already succeeded in SQL Server, so a failure here is logged
    /// and healed by a reindex.
    /// </summary>
    Task SyncAsync(IReadOnlyCollection<int> paintIds, CancellationToken ct);

    /// <summary>Rebuilds the whole index from the database. Throws when the engine cannot be reached.</summary>
    /// <returns>How many paints are indexed.</returns>
    Task<int> ReindexAsync(CancellationToken ct);

    /// <summary>Creates the index with its settings when it is missing and, when asked and it holds nothing, fills it. Throws when the engine cannot be reached.</summary>
    /// <returns>How many paints it indexed, 0 if it did not need to.</returns>
    Task<int> EnsureReadyAsync(bool fillWhenEmpty, CancellationToken ct);
}

/// <summary>Search is not configured: every list uses SQL, as before search existed.</summary>
public sealed class NoPaintSearch : IPaintSearch
{
    public bool IsEnabled => false;
    public Task<IReadOnlyList<int>?> FindAsync(PaintSearchRequest request, CancellationToken ct) => Task.FromResult<IReadOnlyList<int>?>(null);
    public Task SyncAsync(IReadOnlyCollection<int> paintIds, CancellationToken ct) => Task.CompletedTask;
    public Task<int> ReindexAsync(CancellationToken ct) => throw new InvalidOperationException("Search is not configured (Meilisearch:Url).");
    public Task<int> EnsureReadyAsync(bool fillWhenEmpty, CancellationToken ct) => Task.FromResult(0);
}

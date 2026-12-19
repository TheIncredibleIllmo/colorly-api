using System.Data;
using Dapper;
using Meilisearch;
using Microsoft.Extensions.Logging;

namespace Colorly.Core.Search;

/// <summary>What every request shares: the connection to the engine, whether the index is set up, and whether the engine was just seen failing.</summary>
public sealed class MeilisearchState(MeilisearchOptions options, TimeProvider time)
{
    private readonly object _lock = new();
    private DateTimeOffset _unavailableUntil = DateTimeOffset.MinValue;

    public MeilisearchOptions Options { get; } = options;

    public MeilisearchClient Client { get; } = new(
        new HttpClient { BaseAddress = new Uri(options.Url!.TrimEnd('/') + "/"), Timeout = options.Timeout }, options.MasterKey);

    public SemaphoreSlim SetupGate { get; } = new(1, 1);

    /// <summary>The index exists and has its settings (known true only after this process has applied them).</summary>
    public volatile bool IsSetUp;

    public bool IsUnavailable => time.GetUtcNow() < _unavailableUntil;

    public void MarkUnavailable()
    {
        lock (_lock)
            _unavailableUntil = time.GetUtcNow() + Options.RetryAfter;
    }

    public void MarkAvailable()
    {
        lock (_lock)
            _unavailableUntil = DateTimeOffset.MinValue;
    }
}

public sealed class MeilisearchPaintSearch(MeilisearchState state, IDbConnection db, ILogger<MeilisearchPaintSearch> logger) : IPaintSearch
{
    /// <summary>Most paints one search returns. The whole catalog is a few thousand, so a broad word still reaches everything the filters keep.</summary>
    private const int MaxHits = 5000;
    private const int WriteBatchSize = 1000;
    private static readonly TimeSpan TaskTimeout = TimeSpan.FromSeconds(30);

    private sealed record Hit(int Id);

    public bool IsEnabled => true;

    private Meilisearch.Index Index => state.Client.Index(state.Options.Index);

    public async Task<IReadOnlyList<int>?> FindAsync(PaintSearchRequest request, CancellationToken ct)
    {
        if (state.IsUnavailable || string.IsNullOrWhiteSpace(request.Text))
            return null;

        try
        {
            // Every word must match (with typos allowed): "70.952" finds nothing instead of everything starting 70.
            var query = new SearchQuery
            {
                Limit = MaxHits,
                AttributesToRetrieve = ["id"],
                MatchingStrategy = "all",
                Filter = BuildFilter(request)
            };
            var result = await Index.SearchAsync<Hit>(request.Text.Trim(), query, ct);
            state.MarkAvailable();
            return [.. result.Hits.Select(hit => hit.Id)];
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            state.MarkUnavailable();
            logger.LogWarning(exception, "Paint search is unavailable; using SQL for {RetryAfter}", state.Options.RetryAfter);
            return null;
        }
    }

    public async Task SyncAsync(IReadOnlyCollection<int> paintIds, CancellationToken ct)
    {
        if (paintIds.Count == 0)
            return;
        if (state.IsUnavailable)
        {
            logger.LogWarning("Paint search is unavailable; {Count} paint(s) were not indexed. Reindex to catch up", paintIds.Count);
            return;
        }

        try
        {
            await EnsureIndexAsync(ct);
            var ids = paintIds.Distinct().ToList();
            var documents = await LoadDocumentsAsync(string.Join(',', ids), ct);

            if (documents.Count > 0)
                await AddAsync(documents, ct);

            var gone = ids.Except(documents.Select(document => document.Id)).Select(id => id.ToString()).ToList();
            if (gone.Count > 0)
                await WaitAsync(await Index.DeleteDocumentsAsync(gone, ct), ct);
            state.MarkAvailable();
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            state.MarkUnavailable();
            logger.LogWarning(exception, "Could not index {Count} paint(s); search will miss them until a reindex", paintIds.Count);
        }
    }

    public async Task<int> ReindexAsync(CancellationToken ct)
    {
        await EnsureIndexAsync(ct);
        var documents = await LoadDocumentsAsync(null, ct);

        // Emptying first leaves a short gap in which a search finds nothing, and the lists then use SQL.
        await WaitAsync(await Index.DeleteAllDocumentsAsync(ct), ct);
        await AddAsync(documents, ct);
        state.MarkAvailable();
        return documents.Count;
    }

    public async Task<int> EnsureReadyAsync(bool fillWhenEmpty, CancellationToken ct)
    {
        await EnsureIndexAsync(ct);
        state.MarkAvailable();
        if (!fillWhenEmpty)
            return 0;

        var stats = await Index.GetStatsAsync(ct);
        if (stats.NumberOfDocuments > 0)
            return 0;
        return await ReindexAsync(ct);
    }

    private async Task AddAsync(IReadOnlyList<PaintSearchDocument> documents, CancellationToken ct)
    {
        foreach (var batch in documents.Chunk(WriteBatchSize))
            await WaitAsync(await Index.AddDocumentsAsync(batch, "id", cancellationToken: ct), ct);
    }

    private async Task<IReadOnlyList<PaintSearchDocument>> LoadDocumentsAsync(string? paintIds, CancellationToken ct) =>
        [.. (await db.QueryAsync<PaintSearchDocument.Row>(new CommandDefinition(
            "sp_ListPaintSearchDocuments", new { PaintIds = paintIds }, commandType: CommandType.StoredProcedure, cancellationToken: ct)))
            .Select(row => row.ToDocument())];

    /// <summary>Creates the index if it is missing and applies the settings, once per process (and again on the next call after a failure).</summary>
    private async Task EnsureIndexAsync(CancellationToken ct)
    {
        if (state.IsSetUp)
            return;

        await state.SetupGate.WaitAsync(ct);
        try
        {
            if (state.IsSetUp)
                return;

            // Updating the settings of an index that does not exist creates it.
            await WaitAsync(await Index.UpdateSettingsAsync(Settings(), ct), ct);
            state.IsSetUp = true;
        }
        finally
        {
            state.SetupGate.Release();
        }
    }

    internal static Settings Settings() => new()
    {
        // Most important first: a hit in the name outranks one in the brand.
        SearchableAttributes = ["name", "nameEs", "brandCode", "codeNormalized", "packageCodes", "brand", "category"],
        FilterableAttributes = ["brandId", "brand", "category"],
        DisplayedAttributes = ["id"],
        TypoTolerance = new TypoTolerance
        {
            Enabled = true,
            // Paint names are short and people type them without vowels ("gld", "skn tone"): allow a typo from three
            // letters, two from seven. The best match still comes first, so the extra hits only fill the end of the list.
            MinWordSizeForTypos = new TypoTolerance.TypoSize { OneTypo = 3, TwoTypos = 7 },
            // 70.951 and 70.952 are different paints, not a typo of each other.
            DisableOnAttributes = ["brandCode", "codeNormalized", "packageCodes"]
        },
        Pagination = new Pagination { MaxTotalHits = MaxHits }
    };

    private async Task WaitAsync(TaskInfo task, CancellationToken ct)
    {
        var finished = await Index.WaitForTaskAsync(task.TaskUid, TaskTimeout.TotalMilliseconds, 25, ct);
        if (finished.Status != TaskInfoStatus.Succeeded)
            throw new InvalidOperationException($"Meilisearch task {task.TaskUid} ended as {finished.Status}: {finished.Error?["message"]}");
    }

    private static string? BuildFilter(PaintSearchRequest request)
    {
        var filters = new List<string>();
        if (request.BrandId is { } brandId)
            filters.Add($"brandId = {brandId}");
        if (!string.IsNullOrWhiteSpace(request.Brand))
            filters.Add($"brand = {Quote(request.Brand.Trim())}");
        if (!string.IsNullOrWhiteSpace(request.Category))
            filters.Add($"category = {Quote(request.Category.Trim())}");
        return filters.Count == 0 ? null : string.Join(" AND ", filters);
    }

    private static string Quote(string value) => $"\"{value.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"";
}

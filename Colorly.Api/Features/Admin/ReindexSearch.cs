using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.RateLimiting;
using Colorly.Api.Common.Results;
using Colorly.Core.Search;

namespace Colorly.Api.Features.Admin;

public sealed record ReindexSearchCommand : ICommand;

public sealed record ReindexSearchResult(int Indexed);

public static class ReindexSearchHandler
{
    public static async Task<Result<ReindexSearchResult>> Handle(ReindexSearchCommand command, IPaintSearch search, ILogger<ReindexSearchCommand> logger, CancellationToken ct)
    {
        if (!search.IsEnabled)
            return Result<ReindexSearchResult>.Failure(Error.Unavailable("Search.NotConfigured", "Search is not configured."));

        try
        {
            var indexed = await search.ReindexAsync(ct);
            logger.LogInformation("Search index rebuilt: {Indexed} paints", indexed);
            return Result<ReindexSearchResult>.Success(new(indexed));
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or InvalidOperationException
                                              or Meilisearch.MeilisearchCommunicationError or Meilisearch.MeilisearchApiError)
        {
            logger.LogError(exception, "Search index rebuild failed");
            return Result<ReindexSearchResult>.Failure(Error.Unavailable("Search.Unavailable", "The search engine could not be reached."));
        }
    }
}

public sealed class ReindexSearchEndpoint : IAdminEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/admin/search/reindex", async (IPaintSearch search, ILogger<ReindexSearchCommand> logger, CancellationToken ct) =>
                (await ReindexSearchHandler.Handle(new ReindexSearchCommand(), search, logger, ct)).ToHttpResult())
            .RequireRateLimiting(RateLimitSetup.ReindexSearch)
            .WithName("ReindexSearch")
            .WithTags("Admin")
            .WithSummary("Rebuild the search index from the database (Admin)")
            .Produces<ReindexSearchResult>()
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
}

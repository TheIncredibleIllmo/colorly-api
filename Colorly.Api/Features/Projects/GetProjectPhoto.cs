using System.Data;
using System.Security.Claims;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.ProjectPhotos;
using Colorly.Api.Common.Results;
using Dapper;
using FluentValidation;

namespace Colorly.Api.Features.Projects;

public sealed record GetProjectPhotoQuery(int ProjectId, int PhotoId, string Size, string UserId) : IQuery;

public sealed class GetProjectPhotoValidator : AbstractValidator<GetProjectPhotoQuery>
{
    public GetProjectPhotoValidator()
    {
        RuleFor(query => query.ProjectId).GreaterThan(0).OverridePropertyName("id");
        RuleFor(query => query.PhotoId).GreaterThan(0).OverridePropertyName("photoId");
        RuleFor(query => query.Size)
            .Must(size => size is ProjectPhotoSizes.Small or ProjectPhotoSizes.Large)
            .OverridePropertyName("size")
            .WithMessage($"The size must be {ProjectPhotoSizes.Small} or {ProjectPhotoSizes.Large}.");
    }
}

public static class GetProjectPhotoHandler
{
    public static async Task<Result<Stream>> Handle(GetProjectPhotoQuery query, IDbConnection db, IProjectPhotoStore store, CancellationToken ct)
    {
        var name = await db.QuerySingleOrDefaultAsync<string>(new CommandDefinition(
            "sp_GetProjectPhoto", new { query.PhotoId, query.ProjectId, query.UserId },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        return name is not null && await store.OpenAsync(query.UserId, query.ProjectId, name, query.Size, ct) is { } picture
            ? Result<Stream>.Success(picture)
            : Result<Stream>.Failure(ProjectData.PhotoNotFound);
    }
}

public sealed class GetProjectPhotoEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/projects/{id:int}/photos/{photoId:int}/{size}", async (int id, int photoId, string size, ClaimsPrincipal user, HttpContext http,
                IValidator<GetProjectPhotoQuery> validator, IDbConnection db, IProjectPhotoStore store, CancellationToken ct) =>
            {
                var query = new GetProjectPhotoQuery(id, photoId, size, user.UserId());
                if (await validator.ProblemIfInvalidAsync(query, ct) is { } problem)
                    return problem;

                var result = await GetProjectPhotoHandler.Handle(query, db, store, ct);
                if (!result.IsSuccess)
                    return result.ToHttpResult();

                http.Response.Headers.CacheControl = "private, no-store"; // a personal photo: no shared or lasting copy
                return Results.Stream(result.Value!, "image/webp");
            })
            .WithName("GetProjectPhoto")
            .WithTags("Projects")
            .WithSummary("One of your project's photos, small (sm) or large (lg); someone else's is 404")
            .Produces(StatusCodes.Status200OK, contentType: "image/webp")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem();
}

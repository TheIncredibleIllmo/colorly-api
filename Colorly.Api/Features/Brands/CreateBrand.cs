using System.Data;
using Colorly.Api.Common.Caching;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Results;
using Colorly.Core.Search;
using FluentValidation;

namespace Colorly.Api.Features.Brands;

public sealed record CreateBrandCommand : BrandFields, ICommand;

public sealed class CreateBrandValidator : BrandFieldsValidator<CreateBrandCommand>;

public static class CreateBrandHandler
{
    public static Task<Result<BrandAdminDto>> Handle(CreateBrandCommand command, IDbConnection db, ICatalogCache cache, IPaintSearch search, CancellationToken ct) =>
        BrandWrites.SaveAsync(db, cache, search, "sp_CreateBrand",
            new { Name = command.Name.Trim(), Slug = command.SlugOrFromName, command.LogoUrl }, ct);
}

public sealed class CreateBrandEndpoint : IAdminEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/admin/brands", async (CreateBrandCommand command, IValidator<CreateBrandCommand> validator,
                IDbConnection db, ICatalogCache cache, IPaintSearch search, CancellationToken ct) =>
                await validator.ProblemIfInvalidAsync(command, ct)
                    ?? (await CreateBrandHandler.Handle(command, db, cache, search, ct)).ToHttpResult(StatusCodes.Status201Created))
            .WithName("CreateBrand")
            .WithTags("Admin")
            .WithSummary("Add a brand (Admin)")
            .Produces<BrandAdminDto>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);
}

using System.Data;
using System.Text.Json.Serialization;
using Colorlyb.Api.Common.Caching;
using Colorlyb.Api.Common.Cqrs;
using Colorlyb.Api.Common.Endpoints;
using Colorlyb.Api.Common.Extensions;
using Colorlyb.Api.Common.Results;
using Colorlyb.Core.Search;
using FluentValidation;

namespace Colorlyb.Api.Features.Brands;

/// <summary>The whole brand, as the Admin form sends it. IsActive false retires it from the pickers; its paints stay.</summary>
public sealed record UpdateBrandCommand : BrandFields, ICommand
{
    [JsonIgnore] // from the route
    public int Id { get; init; }

    public required bool IsActive { get; init; }
}

public sealed class UpdateBrandValidator : BrandFieldsValidator<UpdateBrandCommand>
{
    public UpdateBrandValidator() => RuleFor(command => command.Id).GreaterThan(0).OverridePropertyName("id");
}

public static class UpdateBrandHandler
{
    public static Task<Result<BrandAdminDto>> Handle(UpdateBrandCommand command, IDbConnection db, ICatalogCache cache, IPaintSearch search, CancellationToken ct) =>
        BrandWrites.SaveAsync(db, cache, search, "sp_UpdateBrand",
            new { BrandId = command.Id, Name = command.Name.Trim(), Slug = command.SlugOrFromName, command.LogoUrl, command.IsActive }, ct);
}

public sealed class UpdateBrandEndpoint : IAdminEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("/admin/brands/{id:int}", async (int id, UpdateBrandCommand command, IValidator<UpdateBrandCommand> validator,
                IDbConnection db, ICatalogCache cache, IPaintSearch search, CancellationToken ct) =>
            {
                command = command with { Id = id };
                return await validator.ProblemIfInvalidAsync(command, ct)
                    ?? (await UpdateBrandHandler.Handle(command, db, cache, search, ct)).ToHttpResult();
            })
            .WithName("UpdateBrand")
            .WithTags("Admin")
            .WithSummary("Edit a brand: name, slug, logo address, active (Admin)")
            .Produces<BrandAdminDto>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}

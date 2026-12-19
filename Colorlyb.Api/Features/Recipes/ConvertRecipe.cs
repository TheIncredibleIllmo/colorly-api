using System.Data;
using System.Security.Claims;
using Colorlyb.Api.Common.Contracts;
using Colorlyb.Api.Common.Cqrs;
using Colorlyb.Api.Common.Endpoints;
using Colorlyb.Api.Common.Extensions;
using Colorlyb.Api.Common.FeatureFlags;
using Colorlyb.Api.Common.Identity;
using Colorlyb.Api.Common.Results;
using Dapper;
using FluentValidation;
using Microsoft.FeatureManagement;

namespace Colorlyb.Api.Features.Recipes;

/// <summary>Converts one of the caller's own recipes to a brand. It reads and computes; nothing is saved.</summary>
public sealed record ConvertRecipeQuery(int RecipeId, int TargetBrandId, string UserId) : IQuery;

/// <summary>One ingredient: what the recipe uses, and the closest paint of the target brand (none if it has no paints).</summary>
public sealed record ConvertedIngredientDto(
    int Order, decimal Ratio, PaintDto OriginalPaint, PaintMatchDto? EquivalentPaint, int? Confidence);

public sealed record ConvertedRecipeDto(
    int RecipeId, string OriginalRecipeName, int TargetBrandId, string TargetBrand,
    bool IsComplete, bool HasPoorMatch, IReadOnlyList<ConvertedIngredientDto> Ingredients);

public sealed class ConvertRecipeValidator : AbstractValidator<ConvertRecipeQuery>
{
    public ConvertRecipeValidator()
    {
        RuleFor(query => query.RecipeId).GreaterThan(0).OverridePropertyName("id");
        RuleFor(query => query.TargetBrandId).GreaterThan(0).WithMessage("targetBrandId is required.");
    }
}

public static class ConvertRecipeHandler
{
    private const string PoorMatch = "PoorMatch";

    private sealed record BrandName
    {
        public int Id { get; init; }
        public string Name { get; init; } = "";
    }

    public static async Task<Result<ConvertedRecipeDto>> Handle(
        ConvertRecipeQuery query, IDbConnection db, IFeatureManager features, CancellationToken ct)
    {
        if (!await features.IsEnabledAsync(Flags.RecipeConversionEnabled, ct))
            return Result<ConvertedRecipeDto>.Failure(
                Error.Unavailable("Conversion.Disabled", "Converting a recipe to another brand is not available."));

        // Only brands still offered in pickers; a retired brand is not a conversion target.
        var brands = await db.QueryAsync<BrandName>(new CommandDefinition(
            "sp_ListBrands", new { ActiveOnly = true }, commandType: CommandType.StoredProcedure, cancellationToken: ct));
        if (brands.FirstOrDefault(brand => brand.Id == query.TargetBrandId) is not { } target)
            return Result<ConvertedRecipeDto>.Failure(
                Error.Validation("TargetBrandId", "The brand does not exist or is not available."));

        // Owner only, even for an Admin: converting is working with the recipe, not reading it for support.
        var recipe = await RecipeData.GetAsync(db, query.RecipeId, query.UserId, isAdmin: false, ct);
        if (recipe is null)
            return Result<ConvertedRecipeDto>.Failure(RecipeData.NotFound);

        var ingredients = new List<ConvertedIngredientDto>();
        foreach (var ingredient in recipe.Ingredients)
        {
            var paint = ingredient.Paint;
            // The nearest paint of the target brand, however far; the procedure marks a distant one PoorMatch.
            var equivalent = await db.QueryFirstOrDefaultAsync<PaintMatchDto>(new CommandDefinition(
                "sp_FindEquivalentPaints",
                new { paint.RgbR, paint.RgbG, paint.RgbB, TargetBrandId = target.Id, Take = 1 },
                commandType: CommandType.StoredProcedure, cancellationToken: ct));

            ingredients.Add(new(ingredient.Order, ingredient.Ratio, paint, equivalent, equivalent?.Confidence));
        }

        return Result<ConvertedRecipeDto>.Success(new(
            recipe.Id, recipe.Name, target.Id, target.Name,
            IsComplete: ingredients.All(i => i.EquivalentPaint is not null),
            HasPoorMatch: ingredients.Any(i => i.EquivalentPaint?.MatchQuality == PoorMatch),
            ingredients));
    }
}

public sealed class ConvertRecipeEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/recipes/{id:int}/convert", async (
                int id, ClaimsPrincipal user, IValidator<ConvertRecipeQuery> validator, IDbConnection db, IFeatureManager features,
                CancellationToken ct, int? targetBrandId) =>
            {
                var query = new ConvertRecipeQuery(id, targetBrandId ?? 0, user.UserId());
                return await validator.ProblemIfInvalidAsync(query, ct)
                    ?? (await ConvertRecipeHandler.Handle(query, db, features, ct)).ToHttpResult();
            })
            .WithName("ConvertRecipe")
            .WithTags("Recipes")
            .WithSummary("The closest paints of another brand for each ingredient of your recipe")
            .Produces<ConvertedRecipeDto>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
}

using System.Data;
using System.Security.Claims;
using Colorly.Api.Common.Colors;
using Colorly.Api.Common.Contracts;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.FeatureFlags;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.Results;
using Colorly.Core;
using Dapper;
using FluentValidation;
using Microsoft.FeatureManagement;

namespace Colorly.Api.Features.Recipes;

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
        ConvertRecipeQuery query, IDbConnection db, CatalogColors colors, IFeatureManager features, CancellationToken ct)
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

        // The nearest paint of the target brand, however far (a distant one is marked PoorMatch). A paint with no color, such as
        // a varnish, has none.
        var withColor = recipe.Ingredients.Where(ingredient => ingredient.Paint.RgbR is not null).ToList();
        var nearest = await colors.NearestAsync(
            [.. withColor.Select(i => ColorMath.ToLab(i.Paint.RgbR!.Value, i.Paint.RgbG!.Value, i.Paint.RgbB!.Value))],
            take: 1, ct, where: paint => paint.BrandId == target.Id);
        var equivalents = withColor.Zip(nearest).ToDictionary(pair => pair.First.Order, pair => pair.Second.FirstOrDefault());
        var ingredients = recipe.Ingredients.Select(ingredient =>
        {
            var equivalent = equivalents.GetValueOrDefault(ingredient.Order);
            return new ConvertedIngredientDto(ingredient.Order, ingredient.Ratio, ingredient.Paint, equivalent, equivalent?.Confidence);
        }).ToList();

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
                int id, ClaimsPrincipal user, IValidator<ConvertRecipeQuery> validator, IDbConnection db, CatalogColors colors, IFeatureManager features,
                CancellationToken ct, int? targetBrandId) =>
            {
                var query = new ConvertRecipeQuery(id, targetBrandId ?? 0, user.UserId());
                return await validator.ProblemIfInvalidAsync(query, ct)
                    ?? (await ConvertRecipeHandler.Handle(query, db, colors, features, ct)).ToHttpResult();
            })
            .WithName("ConvertRecipe")
            .WithTags("Recipes")
            .WithSummary("The closest paints of another brand for each ingredient of your recipe")
            .Produces<ConvertedRecipeDto>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
}

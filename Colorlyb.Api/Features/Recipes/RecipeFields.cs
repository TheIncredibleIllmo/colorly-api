using System.Data;
using FluentValidation;
using Dapper;

namespace Colorlyb.Api.Features.Recipes;

public sealed record RecipeIngredientInput(int PaintId, decimal Ratio, int Order);

/// <summary>What an owner enters for a recipe; shared by create and edit.</summary>
public abstract record RecipeFields
{
    public const int MaxIngredients = 20;

    public required string Name { get; init; }
    public string? Description { get; init; }
    public required IReadOnlyList<RecipeIngredientInput> Ingredients { get; init; }

    /// <summary>The values as stored: trimmed, a blank description as null. Call after validation.</summary>
    public DynamicParameters ToParameters()
    {
        var ingredients = new DataTable();
        ingredients.Columns.Add("PaintId", typeof(int));
        ingredients.Columns.Add("Ratio", typeof(decimal));
        ingredients.Columns.Add("Order", typeof(short));
        foreach (var ingredient in Ingredients)
            ingredients.Rows.Add(ingredient.PaintId, ingredient.Ratio, (short)ingredient.Order);

        var parameters = new DynamicParameters();
        parameters.Add("Name", Name.Trim());
        parameters.Add("Description", string.IsNullOrWhiteSpace(Description) ? null : Description.Trim());
        parameters.Add("Ingredients", ingredients.AsTableValuedParameter("dbo.RecipeIngredientTableType"));
        return parameters;
    }
}

public abstract class RecipeFieldsValidator<T> : AbstractValidator<T> where T : RecipeFields
{
    protected RecipeFieldsValidator()
    {
        RuleFor(recipe => recipe.Name).NotEmpty().MaximumLength(128);
        RuleFor(recipe => recipe.Description).MaximumLength(1024);

        RuleFor(recipe => recipe.Ingredients)
            .NotNull()
            .Must(ingredients => ingredients is { Count: >= 1 and <= RecipeFields.MaxIngredients })
            .WithMessage($"A recipe needs between 1 and {RecipeFields.MaxIngredients} ingredients.");

        RuleForEach(recipe => recipe.Ingredients).ChildRules(ingredient =>
        {
            ingredient.RuleFor(i => i.PaintId).GreaterThan(0);
            ingredient.RuleFor(i => i.Ratio)
                .GreaterThan(0).LessThanOrEqualTo(1)
                .Must(ratio => ratio == decimal.Round(ratio, 2)).WithMessage("A ratio has at most two decimals.");
            ingredient.RuleFor(i => i.Order).InclusiveBetween(0, short.MaxValue);
        });

        When(recipe => recipe.Ingredients is { Count: >= 1 and <= RecipeFields.MaxIngredients }, () =>
        {
            RuleFor(recipe => recipe.Ingredients)
                .Must(ingredients => ingredients.Sum(i => i.Ratio) == 1m)
                .WithMessage("The ratios must add up to 1.0.")
                .Must(ingredients => ingredients.Select(i => i.Order).Distinct().Count() == ingredients.Count)
                .WithMessage("Each ingredient needs its own position (order).");
        });
    }
}

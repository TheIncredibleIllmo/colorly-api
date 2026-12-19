namespace Colorly.Api.Common.Contracts;

public sealed record RecipeIngredientDto(int PaintId, PaintDto Paint, decimal Ratio, int Order);

// MissingIngredients: how many ingredients are not in Ingredients because an Admin deleted their paint. Saving the recipe clears it.
public sealed record RecipeDto(
    int Id, string Name, string? Description, DateTime CreatedAt, DateTime? UpdatedAt,
    IReadOnlyList<RecipeIngredientDto> Ingredients, int MissingIngredients = 0);

namespace Colorly.Api.Common.Contracts;

public sealed record RecipeIngredientDto(int PaintId, PaintDto Paint, decimal Ratio, int Order, bool InExistences = false);

// MissingIngredients: how many ingredients are not in Ingredients because an Admin deleted their paint. Saving the recipe clears it.
// PredictedHex: the color the mix should give, an estimate. Null when a paint is missing or none has a color.
public sealed record RecipeDto(
    int Id, string Name, string? Description, DateTime CreatedAt, DateTime? UpdatedAt,
    IReadOnlyList<RecipeIngredientDto> Ingredients, int MissingIngredients = 0, string? PredictedHex = null);

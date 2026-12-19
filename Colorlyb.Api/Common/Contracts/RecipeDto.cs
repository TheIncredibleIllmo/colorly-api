namespace Colorlyb.Api.Common.Contracts;

public sealed record RecipeIngredientDto(int PaintId, PaintDto Paint, decimal Ratio, int Order);

public sealed record RecipeDto(
    int Id, string Name, string? Description, DateTime CreatedAt, DateTime? UpdatedAt,
    IReadOnlyList<RecipeIngredientDto> Ingredients);

using System.Data;
using Colorly.Api.Common.Contracts;
using Colorly.Api.Common.Results;
using Colorly.Core;
using Dapper;
using Microsoft.Data.SqlClient;

namespace Colorly.Api.Features.Recipes;

/// <summary>Reads a recipe back and translates write errors; shared by the recipe slices.</summary>
internal static class RecipeData
{
    public static readonly Error NotFound = Error.NotFound("Recipe.NotFound", "The recipe does not exist.");

    private static readonly Error UnknownPaint = Error.Validation("Ingredients", "One of the paints does not exist.");

    private sealed record Header(int Id, string UserId, string Name, string? Description, DateTime CreatedAt, DateTime? UpdatedAt, int MissingIngredients);

    private sealed record IngredientRow : PaintDto
    {
        public int PaintId { get; init; }
        public decimal Ratio { get; init; }
        public int Order { get; init; }
        public bool InExistences { get; init; }
    }

    /// <summary>The recipe, or null if it doesn't exist, was removed, or isn't the caller's (an Admin may read any).</summary>
    public static async Task<RecipeDto?> GetAsync(IDbConnection db, int id, string userId, bool isAdmin, CancellationToken ct)
    {
        await using var results = await db.QueryMultipleAsync(new CommandDefinition(
            "sp_GetRecipeById", new { RecipeId = id, UserId = userId, IsAdmin = isAdmin },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        var header = await results.ReadSingleOrDefaultAsync<Header>();
        if (header is null)
            return null;

        var ingredients = (await results.ReadAsync<IngredientRow>())
            .Select(row => new RecipeIngredientDto(row.PaintId, row, row.Ratio, row.Order, row.InExistences))
            .ToList();

        return new RecipeDto(header.Id, header.Name, header.Description, Utc(header.CreatedAt),
            header.UpdatedAt is { } updated ? Utc(updated) : null, ingredients, header.MissingIngredients,
            header.MissingIngredients > 0 ? null : Predict(ingredients));
    }

    /// <summary>A medium or varnish has no color of its own, so it does not change the prediction.</summary>
    private static string? Predict(IEnumerable<RecipeIngredientDto> ingredients)
    {
        MixPart[] parts = [.. ingredients
            .Where(ingredient => ingredient.Paint is { RgbR: not null, RgbG: not null, RgbB: not null })
            .Select(ingredient => new MixPart(
                ingredient.Paint.RgbR!.Value, ingredient.Paint.RgbG!.Value, ingredient.Paint.RgbB!.Value, (double)ingredient.Ratio))];
        if (parts.Length == 0)
            return null;

        var (r, g, b) = PaintMixer.Mix(parts);
        return HexColor.Format(r, g, b);
    }

    /// <summary>The foreign key to Paints failed: an ingredient names a paint that is not in the database.</summary>
    public static bool IsUnknownPaint(SqlException error) => error.Number == 547 && error.Message.Contains("FK_Paint");

    public static Error UnknownPaintError => UnknownPaint;

    private static DateTime Utc(DateTime stored) => DateTime.SpecifyKind(stored, DateTimeKind.Utc);
}

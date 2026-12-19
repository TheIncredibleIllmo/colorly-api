using Colorlyb.Api.Features.Recipes;
using FluentValidation.TestHelper;

namespace Colorlyb.Api.Tests.Features.Recipes;

public class CreateRecipeValidatorTests
{
    private static readonly CreateRecipeValidator Validator = new();

    private static CreateRecipeCommand Recipe(params RecipeIngredientInput[] ingredients) =>
        new() { Name = "Rust", Ingredients = ingredients };

    private static RecipeIngredientInput Ingredient(int paintId, decimal ratio, int order) => new(paintId, ratio, order);

    [Fact]
    public void A_recipe_whose_ratios_add_up_to_1_is_valid() =>
        Validator.TestValidate(Recipe(Ingredient(1, 0.6m, 0), Ingredient(2, 0.4m, 1))).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void A_single_ingredient_at_ratio_1_is_valid() =>
        Validator.TestValidate(Recipe(Ingredient(1, 1m, 0))).ShouldNotHaveAnyValidationErrors();

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void The_name_is_required(string name) =>
        Validator.TestValidate(Recipe(Ingredient(1, 1m, 0)) with { Name = name }).ShouldHaveValidationErrorFor(r => r.Name);

    [Fact]
    public void The_description_has_at_most_1024_characters()
    {
        var recipe = Recipe(Ingredient(1, 1m, 0));

        Validator.TestValidate(recipe with { Description = new string('a', 1024) }).ShouldNotHaveValidationErrorFor(r => r.Description);
        Validator.TestValidate(recipe with { Description = new string('a', 1025) }).ShouldHaveValidationErrorFor(r => r.Description);
    }

    [Fact]
    public void A_recipe_needs_at_least_one_ingredient() =>
        Validator.TestValidate(Recipe()).ShouldHaveValidationErrorFor(r => r.Ingredients);

    [Fact]
    public void A_recipe_has_at_most_20_ingredients()
    {
        var ingredients = Enumerable.Range(0, 21).Select(i => Ingredient(i + 1, 1m / 21, i)).ToArray();

        Validator.TestValidate(Recipe(ingredients)).ShouldHaveValidationErrorFor(r => r.Ingredients);
    }

    [Fact]
    public void The_ratios_must_add_up_to_1()
    {
        var result = Validator.TestValidate(Recipe(Ingredient(1, 0.5m, 0), Ingredient(2, 0.4m, 1)));

        Assert.Contains(result.Errors, e => e.ErrorMessage == "The ratios must add up to 1.0.");
    }

    [Fact]
    public void Each_ingredient_needs_its_own_position()
    {
        var result = Validator.TestValidate(Recipe(Ingredient(1, 0.5m, 0), Ingredient(2, 0.5m, 0)));

        Assert.Contains(result.Errors, e => e.ErrorMessage.Contains("its own position"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-0.5)]
    [InlineData(1.5)]
    public void A_ratio_is_above_0_and_at_most_1(double ratio) =>
        Assert.False(Validator.TestValidate(Recipe(Ingredient(1, (decimal)ratio, 0))).IsValid);

    [Fact]
    public void A_ratio_has_at_most_two_decimals() =>
        Assert.False(Validator.TestValidate(Recipe(Ingredient(1, 0.333m, 0), Ingredient(2, 0.667m, 1))).IsValid);

    [Fact]
    public void Thirds_that_do_not_add_up_are_refused_rather_than_rounded() =>
        Assert.False(Validator.TestValidate(Recipe(Ingredient(1, 0.33m, 0), Ingredient(2, 0.33m, 1), Ingredient(3, 0.33m, 2))).IsValid);

    [Fact]
    public void A_paint_id_must_be_positive() =>
        Assert.False(Validator.TestValidate(Recipe(Ingredient(0, 1m, 0))).IsValid);
}

public class ListMyRecipesValidatorTests
{
    private static readonly ListMyRecipesValidator Validator = new();

    [Theory]
    [InlineData(0, 20, true)]
    [InlineData(-1, 20, false)]
    [InlineData(0, 0, false)]
    [InlineData(0, 100, true)]
    [InlineData(0, 101, false)]
    public void Skip_and_take_are_bounded(int skip, int take, bool valid) =>
        Assert.Equal(valid, Validator.TestValidate(new ListMyRecipesQuery("user", skip, take)).IsValid);
}

public class ConvertRecipeValidatorTests
{
    private static readonly ConvertRecipeValidator Validator = new();

    [Fact]
    public void The_target_brand_is_required() =>
        Validator.TestValidate(new ConvertRecipeQuery(1, 0, "user")).ShouldHaveValidationErrorFor(q => q.TargetBrandId);

    [Fact]
    public void A_target_brand_is_valid() =>
        Validator.TestValidate(new ConvertRecipeQuery(1, 4, "user")).ShouldNotHaveAnyValidationErrors();
}

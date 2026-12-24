using Colorly.Api.Features.Admin;
using Colorly.Api.Features.Brands;
using Colorly.Api.Features.Explore;
using Colorly.Api.Features.Inventory;
using Colorly.Api.Features.Paints;
using Colorly.Api.Features.Projects;
using Colorly.Api.Features.Recipes;
using Colorly.Api.Features.ShoppingList;
using FluentValidation;
using FluentValidation.TestHelper;

namespace Colorly.Api.Tests.Features;

/// <summary>A zero or negative id in the route is a bad request (400), not a missing thing (404).</summary>
public class IdValidatorTests
{
    private static void Check<T>(IValidator<T> validator, Func<int, T> message, string key)
    {
        Assert.True(validator.Validate(message(1)).IsValid);
        foreach (var id in new[] { 0, -1, int.MinValue })
        {
            var result = validator.Validate(message(id));
            Assert.False(result.IsValid);
            Assert.Equal(key, Assert.Single(result.Errors).PropertyName);
        }
    }

    [Fact]
    public void Paint_ids() =>
        Check(new GetPaintDetailValidator(), id => new GetPaintDetailQuery(id), "id");

    [Fact]
    public void Brand_ids()
    {
        Check(new ListBrandCategoriesValidator(), id => new ListBrandCategoriesQuery(id), "id");
        Check(new GetExploreBrandValidator(), id => new GetExploreBrandQuery(id), "id");
    }

    [Fact]
    public void Favorite_and_Existences_paint_ids()
    {
        Check(new FavoritePaintValidator(), id => new FavoritePaintCommand("user", id), "paintId");
        Check(new UnfavoritePaintValidator(), id => new UnfavoritePaintCommand("user", id), "paintId");
        Check(new AddToInventoryValidator(), id => new AddToInventoryCommand("user", id), "paintId");
        Check(new RemoveFromInventoryValidator(), id => new RemoveFromInventoryCommand("user", id), "paintId");
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(1, true)]
    [InlineData(999, true)]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    [InlineData(1000, false)]
    public void An_Existences_quantity_is_between_1_and_999(int? quantity, bool valid) =>
        Assert.Equal(valid, new AddToInventoryValidator().Validate(new AddToInventoryCommand("user", 1, quantity)).IsValid);

    [Fact]
    public void Shopping_list_low_stock_and_adjust_paint_ids()
    {
        Check(new AdjustInventoryValidator(), id => new AdjustInventoryCommand("user", id, 1), "paintId");
        Check(new SetLowStockValidator(), id => new SetLowStockCommand("user", id, true), "paintId");
        Check(new AddToShoppingListValidator(), id => new AddToShoppingListCommand("user", id), "paintId");
        Check(new RemoveFromShoppingListValidator(), id => new RemoveFromShoppingListCommand("user", id), "paintId");
        Check(new BuyShoppingListItemValidator(), id => new BuyShoppingListItemCommand("user", id), "paintId");
        Check(new AddRecipePaintsToShoppingListValidator(), id => new AddRecipePaintsToShoppingListCommand("user", id), "recipeId");
        Assert.True(new AddRecipePaintsToShoppingListValidator().Validate(new AddRecipePaintsToShoppingListCommand("user")).IsValid);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(-1, true)]
    [InlineData(100, true)]
    [InlineData(0, false)]
    [InlineData(101, false)]
    [InlineData(-101, false)]
    public void An_adjustment_is_a_small_step_and_never_zero(int delta, bool valid) =>
        Assert.Equal(valid, new AdjustInventoryValidator().Validate(new AdjustInventoryCommand("user", 1, delta)).IsValid);

    [Theory]
    [InlineData(null, true)]
    [InlineData(1, true)]
    [InlineData(999, true)]
    [InlineData(0, false)]
    [InlineData(1000, false)]
    public void A_quantity_to_buy_is_between_1_and_999(int? quantity, bool valid) =>
        Assert.Equal(valid, new AddToShoppingListValidator().Validate(new AddToShoppingListCommand("user", 1, quantity)).IsValid);

    [Theory]
    [InlineData(0, 1, true)]
    [InlineData(0, 100, true)]
    [InlineData(-1, 20, false)]
    [InlineData(0, 0, false)]
    [InlineData(0, 101, false)]
    public void A_page_of_the_shopping_list_or_of_projects_has_bounds(int skip, int take, bool valid)
    {
        Assert.Equal(valid, new GetShoppingListValidator().Validate(new GetShoppingListQuery("user", skip, take)).IsValid);
        Assert.Equal(valid, new ListMyProjectsValidator().Validate(new ListMyProjectsQuery("user", skip, take)).IsValid);
    }

    [Fact]
    public void Project_and_harmony_ids()
    {
        Check(new GetProjectValidator(), id => new GetProjectQuery(id, "user"), "id");
        Check(new DeleteProjectValidator(), id => new DeleteProjectCommand(id, "user"), "id");
        Check(new UpdateProjectValidator(), id => new UpdateProjectCommand { Id = id, Name = "Marines", Steps = [] }, "id");
        Check(new GetPaintHarmoniesValidator(), id => new GetPaintHarmoniesQuery(id), "id");

        Check(new GetProjectPhotoValidator(), id => new GetProjectPhotoQuery(id, 1, "sm", "user"), "id");
        Check(new GetProjectPhotoValidator(), id => new GetProjectPhotoQuery(1, id, "lg", "user"), "photoId");
        Check(new DeleteProjectPhotoValidator(), id => new DeleteProjectPhotoCommand(id, 1, "user"), "id");
        Check(new DeleteProjectPhotoValidator(), id => new DeleteProjectPhotoCommand(1, id, "user"), "photoId");
        Check(new SaveProjectPhotoColorsValidator(), id => new SaveProjectPhotoColorsCommand { Colors = [], ProjectId = id, PhotoId = 1 }, "id");
        Check(new SaveProjectPhotoColorsValidator(), id => new SaveProjectPhotoColorsCommand { Colors = [], ProjectId = 1, PhotoId = id }, "photoId");
    }

    [Fact]
    public void Recipe_ids()
    {
        Check(new GetRecipeValidator(), id => new GetRecipeQuery(id, "user", false), "id");
        Check(new DeleteRecipeValidator(), id => new DeleteRecipeCommand(id, "user"), "id");
        Check(new ConvertRecipeValidator(), id => new ConvertRecipeQuery(id, 1, "user"), "id");
    }

    [Fact]
    public void Catalog_import_ids()
    {
        Check(new GetCatalogImportValidator(), id => new GetCatalogImportQuery(id), "id");
        Check(new CancelCatalogImportValidator(), id => new CancelCatalogImportCommand(id, "admin"), "id");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Edits_check_the_id_from_the_route(int id)
    {
        var recipe = new UpdateRecipeCommand { Id = id, Name = "Rust", Ingredients = [new(1, 1m, 0)] };
        var paint = new UpdatePaintCommand { Id = id, BrandId = 1, Name = "Red", IsDiscontinued = false };

        new UpdateRecipeValidator().TestValidate(recipe).ShouldHaveValidationErrorFor("id");
        new UpdatePaintValidator(TimeProvider.System).TestValidate(paint).ShouldHaveValidationErrorFor("id");
        new UpdateRecipeValidator().TestValidate(recipe with { Id = 1 }).ShouldNotHaveValidationErrorFor("id");
        new UpdatePaintValidator(TimeProvider.System).TestValidate(paint with { Id = 1 }).ShouldNotHaveValidationErrorFor("id");
    }
}

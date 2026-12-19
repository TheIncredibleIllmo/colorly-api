using Colorlyb.Api.Features.Admin;
using Colorlyb.Api.Features.Brands;
using Colorlyb.Api.Features.Explore;
using Colorlyb.Api.Features.Inventory;
using Colorlyb.Api.Features.Paints;
using Colorlyb.Api.Features.Recipes;
using FluentValidation;
using FluentValidation.TestHelper;

namespace Colorlyb.Api.Tests.Features;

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

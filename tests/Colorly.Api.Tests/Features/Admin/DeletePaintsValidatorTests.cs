using Colorly.Api.Features.Admin;
using FluentValidation.TestHelper;

namespace Colorly.Api.Tests.Features.Admin;

public class DeletePaintsValidatorTests
{
    private static readonly DeletePaintsValidator Validator = new();

    [Fact]
    public void At_least_one_paint_is_required() =>
        Validator.TestValidate(new DeletePaintsCommand([], "admin")).ShouldHaveValidationErrorFor(command => command.Ids);

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void Ids_must_be_positive(int id) =>
        Validator.TestValidate(new DeletePaintsCommand([7, id], "admin")).ShouldHaveValidationErrorFor("Ids[1]");

    [Fact]
    public void At_most_200_paints_can_be_deleted_at_once()
    {
        Validator.TestValidate(new DeletePaintsCommand(Enumerable.Range(1, 200).ToArray(), "admin")).ShouldNotHaveAnyValidationErrors();
        Validator.TestValidate(new DeletePaintsCommand(Enumerable.Range(1, 201).ToArray(), "admin")).ShouldHaveValidationErrorFor(command => command.Ids);
    }
}

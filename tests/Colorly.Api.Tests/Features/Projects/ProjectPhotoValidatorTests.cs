using Colorly.Api.Common.ProjectPhotos;
using Colorly.Api.Features.Projects;
using FluentValidation.TestHelper;

namespace Colorly.Api.Tests.Features.Projects;

public class ProjectPhotoValidatorTests
{
    private static byte[] Jpeg(int length)
    {
        var data = new byte[length];
        (data[0], data[1], data[2]) = (0xFF, 0xD8, 0xFF);
        return data;
    }

    [Theory]
    [InlineData(ProjectPhotoImages.MinBytes, true)]
    [InlineData(ProjectPhotoImages.MaxBytes, true)]
    [InlineData(ProjectPhotoImages.MinBytes - 1, false)]
    [InlineData(ProjectPhotoImages.MaxBytes + 1, false)]
    public void A_photo_is_between_1_KB_and_8_MB(int length, bool valid) =>
        Assert.Equal(valid, new AddProjectPhotoValidator().Validate(new AddProjectPhotoCommand(1, "user", Jpeg(length))).IsValid);

    [Fact]
    public void A_photo_is_a_known_image_of_a_real_project_and_never_written_to_a_log()
    {
        var validator = new AddProjectPhotoValidator();

        validator.TestValidate(new AddProjectPhotoCommand(1, "user", new byte[2000])).ShouldHaveValidationErrorFor("Photo");
        validator.TestValidate(new AddProjectPhotoCommand(0, "user", Jpeg(2000))).ShouldHaveValidationErrorFor("id");
        Assert.Equal(nameof(AddProjectPhotoCommand), new AddProjectPhotoCommand(1, "user", Jpeg(2000)).ToString());
    }

    [Theory]
    [InlineData("sm", true)]
    [InlineData("lg", true)]
    [InlineData("md", false)]
    [InlineData("../lg", false)]
    public void A_photo_is_read_in_one_of_its_two_sizes(string size, bool valid) =>
        Assert.Equal(valid, new GetProjectPhotoValidator().Validate(new GetProjectPhotoQuery(1, 1, size, "user")).IsValid);

    private static SaveProjectPhotoColorsCommand Colors(params ProjectPhotoColorInput[] colors) => new() { Colors = colors, ProjectId = 1, PhotoId = 1 };

    [Fact]
    public void Picked_colors_are_points_on_the_photo_with_a_real_color()
    {
        var validator = new SaveProjectPhotoColorsValidator();

        Assert.True(validator.Validate(Colors()).IsValid); // none left
        Assert.True(validator.Validate(Colors(new(0, 1, "#a1B2c3"), new(0.5m, 0.25m, "#000000", 7))).IsValid);
        validator.TestValidate(Colors(new ProjectPhotoColorInput(1.01m, 0, "#000000"))).ShouldHaveValidationErrorFor("Colors[0].X");
        validator.TestValidate(Colors(new ProjectPhotoColorInput(0, -0.1m, "#000000"))).ShouldHaveValidationErrorFor("Colors[0].Y");
        validator.TestValidate(Colors(new ProjectPhotoColorInput(0, 0, "red"))).ShouldHaveValidationErrorFor("Colors[0].HexCode");
        validator.TestValidate(Colors(new ProjectPhotoColorInput(0, 0, "#000000", 0))).ShouldHaveValidationErrorFor("Colors[0].PaintId");
        validator.TestValidate(Colors([.. Enumerable.Repeat(new ProjectPhotoColorInput(0, 0, "#000000"), 13)])).ShouldHaveValidationErrorFor("Colors");
        validator.TestValidate(Colors() with { Colors = null! }).ShouldHaveValidationErrorFor("Colors");
    }
}

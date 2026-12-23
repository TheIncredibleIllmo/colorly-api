using Colorly.Api.Features.Projects;
using FluentValidation.TestHelper;

namespace Colorly.Api.Tests.Features.Projects;

public class ProjectValidatorTests
{
    private static readonly CreateProjectValidator Validator = new();

    private static CreateProjectCommand Project(params ProjectStepInput[] steps) => new() { Name = "Marines", Steps = steps };

    [Fact]
    public void A_project_may_have_no_steps_yet() => Assert.True(Validator.TestValidate(Project()).IsValid);

    [Fact]
    public void Every_stage_is_accepted_and_an_unknown_one_is_not()
    {
        Assert.True(Validator.TestValidate(Project([.. ProjectFields.Stages.Select(stage => new ProjectStepInput(stage))])).IsValid);
        Validator.TestValidate(Project(new ProjectStepInput("Glue"))).ShouldHaveValidationErrorFor("Steps[0].Stage");
        Validator.TestValidate(Project(new ProjectStepInput(null!))).ShouldHaveValidationErrorFor("Steps[0].Stage");
    }

    [Fact]
    public void A_step_uses_a_paint_or_a_recipe_not_both()
    {
        Assert.True(Validator.TestValidate(Project(new("Layer", PaintId: 1), new("Layer", RecipeId: 1), new("Layer"))).IsValid);
        Validator.TestValidate(Project(new ProjectStepInput("Layer", 1, 1))).ShouldHaveValidationErrorFor("Steps[0].RecipeId");
        Validator.TestValidate(Project(new ProjectStepInput("Layer", RecipeId: 0))).ShouldHaveValidationErrorFor("Steps[0].RecipeId");
        Validator.TestValidate(Project(new ProjectStepInput("Layer", PaintId: 0))).ShouldHaveValidationErrorFor("Steps[0].PaintId");
    }

    [Fact]
    public void Texts_and_steps_have_a_maximum()
    {
        var step = new ProjectStepInput("Layer");
        Assert.True(Validator.TestValidate(Project([.. Enumerable.Repeat(step, 50)])).IsValid);
        Validator.TestValidate(Project([.. Enumerable.Repeat(step, 51)])).ShouldHaveValidationErrorFor(p => p.Steps);
        Validator.TestValidate(Project() with { Name = " " }).ShouldHaveValidationErrorFor(p => p.Name);
        Validator.TestValidate(Project() with { Name = new('a', 129) }).ShouldHaveValidationErrorFor(p => p.Name);
        Validator.TestValidate(Project() with { Notes = new('a', 1025) }).ShouldHaveValidationErrorFor(p => p.Notes);
        Validator.TestValidate(Project(step with { Note = new('a', 513) })).ShouldHaveValidationErrorFor("Steps[0].Note");
    }

    [Fact]
    public void Missing_steps_or_a_null_step_are_an_error_not_a_crash()
    {
        Validator.TestValidate(Project() with { Steps = null! }).ShouldHaveValidationErrorFor(p => p.Steps);
        Assert.False(Validator.TestValidate(Project([null!])).IsValid);
    }
}

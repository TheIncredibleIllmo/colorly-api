using System.Data;
using Dapper;
using FluentValidation;

namespace Colorly.Api.Features.Projects;

/// <summary>
/// One step; steps are done in the order they are sent. Stage is one of ProjectFields.Stages. A step uses one to six different
/// paints, in the order given, or one of your recipes; never both. One with neither is accepted, because a step's only paint
/// can leave the catalog; the app asks for one when a person writes the step.
/// </summary>
public sealed record ProjectStepInput(
    string Stage, IReadOnlyList<int>? PaintIds = null, int? RecipeId = null, string? Note = null, bool IsDone = false);

/// <summary>What an owner enters for a project; shared by create and edit.</summary>
public abstract record ProjectFields
{
    public const int MaxSteps = 50;
    public const int MaxStepPaints = 6;

    public static readonly IReadOnlyList<string> Stages =
        ["Primer", "Basecoat", "Shade", "Layer", "Highlight", "Detail", "Varnish", "Other"];

    public required string Name { get; init; }
    public string? Notes { get; init; }
    public required IReadOnlyList<ProjectStepInput> Steps { get; init; }

    /// <summary>The values as stored: trimmed, blank texts as null, steps numbered from 1. Call after validation.</summary>
    public DynamicParameters ToParameters()
    {
        var steps = new DataTable();
        steps.Columns.Add("Order", typeof(short));
        steps.Columns.Add("Stage", typeof(string));
        steps.Columns.Add("RecipeId", typeof(int));
        steps.Columns.Add("Note", typeof(string));
        steps.Columns.Add("IsDone", typeof(bool));

        var paints = new DataTable();
        paints.Columns.Add("StepOrder", typeof(short));
        paints.Columns.Add("Order", typeof(byte));
        paints.Columns.Add("PaintId", typeof(int));

        foreach (var (index, step) in Steps.Index())
        {
            var order = (short)(index + 1);
            steps.Rows.Add(order, step.Stage, step.RecipeId, Clean(step.Note), step.IsDone);
            foreach (var (paintIndex, paintId) in (step.PaintIds ?? []).Index())
                paints.Rows.Add(order, (byte)(paintIndex + 1), paintId);
        }

        var parameters = new DynamicParameters();
        parameters.Add("Name", Name.Trim());
        parameters.Add("Notes", Clean(Notes));
        parameters.Add("Steps", steps.AsTableValuedParameter("dbo.ProjectStepTableType"));
        parameters.Add("StepPaints", paints.AsTableValuedParameter("dbo.ProjectStepPaintTableType"));
        return parameters;
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}

public abstract class ProjectFieldsValidator<T> : AbstractValidator<T> where T : ProjectFields
{
    protected ProjectFieldsValidator()
    {
        RuleFor(project => project.Name).NotEmpty().MaximumLength(128);
        RuleFor(project => project.Notes).MaximumLength(1024);

        RuleFor(project => project.Steps)
            .NotNull()
            .Must(steps => steps is not { Count: > ProjectFields.MaxSteps })
            .WithMessage($"A project can have at most {ProjectFields.MaxSteps} steps.");

        RuleForEach(project => project.Steps).NotNull().ChildRules(step =>
        {
            step.RuleFor(s => s.Stage).Must(stage => ProjectFields.Stages.Contains(stage))
                .WithMessage($"The stage must be one of: {string.Join(", ", ProjectFields.Stages)}.");
            step.RuleFor(s => s.PaintIds)
                .Must((s, ids) => ids is not { Count: > 0 } || s.RecipeId is null)
                .WithMessage("A step uses paints or a recipe, not both.")
                .Must(ids => ids is not { Count: > ProjectFields.MaxStepPaints })
                .WithMessage($"A step can have at most {ProjectFields.MaxStepPaints} paints.")
                .Must(ids => ids is null || (ids.All(id => id > 0) && ids.Distinct().Count() == ids.Count))
                .WithMessage("Each paint of a step must be a different one.");
            step.RuleFor(s => s.RecipeId).GreaterThan(0);
            step.RuleFor(s => s.Note).MaximumLength(512);
        });
    }
}

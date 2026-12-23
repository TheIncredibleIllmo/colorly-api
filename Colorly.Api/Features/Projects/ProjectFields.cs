using System.Data;
using Dapper;
using FluentValidation;

namespace Colorly.Api.Features.Projects;

/// <summary>
/// One step; steps are done in the order they are sent. Stage is one of ProjectFields.Stages. A step uses a paint, one of
/// your recipes, or neither, never both.
/// </summary>
public sealed record ProjectStepInput(string Stage, int? PaintId = null, int? RecipeId = null, string? Note = null, bool IsDone = false);

/// <summary>What an owner enters for a project; shared by create and edit.</summary>
public abstract record ProjectFields
{
    public const int MaxSteps = 50;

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
        steps.Columns.Add("PaintId", typeof(int));
        steps.Columns.Add("RecipeId", typeof(int));
        steps.Columns.Add("Note", typeof(string));
        steps.Columns.Add("IsDone", typeof(bool));
        foreach (var (index, step) in Steps.Index())
            steps.Rows.Add((short)(index + 1), step.Stage, step.PaintId, step.RecipeId, Clean(step.Note), step.IsDone);

        var parameters = new DynamicParameters();
        parameters.Add("Name", Name.Trim());
        parameters.Add("Notes", Clean(Notes));
        parameters.Add("Steps", steps.AsTableValuedParameter("dbo.ProjectStepTableType"));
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
            step.RuleFor(s => s.PaintId).GreaterThan(0);
            step.RuleFor(s => s.RecipeId).GreaterThan(0)
                .Null().When(s => s.PaintId is not null, ApplyConditionTo.CurrentValidator)
                .WithMessage("A step uses a paint or a recipe, not both.");
            step.RuleFor(s => s.Note).MaximumLength(512);
        });
    }
}

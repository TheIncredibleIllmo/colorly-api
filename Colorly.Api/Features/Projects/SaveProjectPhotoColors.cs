using System.Data;
using System.Security.Claims;
using System.Text.Json.Serialization;
using Colorly.Api.Common.Cqrs;
using Colorly.Api.Common.Endpoints;
using Colorly.Api.Common.Extensions;
using Colorly.Api.Common.Identity;
using Colorly.Api.Common.Results;
using Colorly.Core;
using Dapper;
using FluentValidation;

namespace Colorly.Api.Features.Projects;

/// <summary>A point on the photo, as parts of its width and height (0 to 1), its color, and the paint chosen for it.</summary>
public sealed record ProjectPhotoColorInput(decimal X, decimal Y, string HexCode, int? PaintId = null);

public sealed record SaveProjectPhotoColorsCommand : ICommand
{
    public const int MaxColors = 12;

    /// <summary>All the photo's colors, in order; they replace the ones it had.</summary>
    public required IReadOnlyList<ProjectPhotoColorInput> Colors { get; init; }

    [JsonIgnore] // from the route
    public int ProjectId { get; init; }

    [JsonIgnore] // from the route
    public int PhotoId { get; init; }

    [JsonIgnore] // from the token, never from the request body
    public string UserId { get; init; } = "";
}

public sealed class SaveProjectPhotoColorsValidator : AbstractValidator<SaveProjectPhotoColorsCommand>
{
    public SaveProjectPhotoColorsValidator()
    {
        RuleFor(command => command.ProjectId).GreaterThan(0).OverridePropertyName("id");
        RuleFor(command => command.PhotoId).GreaterThan(0).OverridePropertyName("photoId");
        RuleFor(command => command.Colors)
            .NotNull()
            .Must(colors => colors is not { Count: > SaveProjectPhotoColorsCommand.MaxColors })
            .WithMessage($"A photo can have at most {SaveProjectPhotoColorsCommand.MaxColors} colors.");
        RuleForEach(command => command.Colors).NotNull().ChildRules(color =>
        {
            color.RuleFor(c => c.X).InclusiveBetween(0, 1);
            color.RuleFor(c => c.Y).InclusiveBetween(0, 1);
            color.RuleFor(c => c.HexCode).Must(hex => HexColor.TryParse(hex, out _, out _, out _))
                .WithMessage("Each color must be written as #RRGGBB.");
            color.RuleFor(c => c.PaintId).GreaterThan(0);
        });
    }
}

public static class SaveProjectPhotoColorsHandler
{
    /// <summary>What sp_SaveProjectPhotoColors answers in @Outcome.</summary>
    private enum Outcome { Saved = 0, NotFound = 1, UnknownPaint = 3 }

    public static async Task<Result<ProjectDto>> Handle(SaveProjectPhotoColorsCommand command, IDbConnection db, CancellationToken ct)
    {
        var colors = new DataTable();
        colors.Columns.Add("Order", typeof(byte));
        colors.Columns.Add("X", typeof(decimal));
        colors.Columns.Add("Y", typeof(decimal));
        colors.Columns.Add("HexCode", typeof(string));
        colors.Columns.Add("PaintId", typeof(int));
        foreach (var (index, color) in command.Colors.Index())
            colors.Rows.Add((byte)(index + 1), decimal.Round(color.X, 4), decimal.Round(color.Y, 4), color.HexCode.ToUpperInvariant(), color.PaintId);

        var parameters = new DynamicParameters(new
        {
            command.PhotoId,
            command.ProjectId,
            command.UserId,
            Colors = colors.AsTableValuedParameter("dbo.ProjectPhotoColorTableType")
        });
        parameters.Add("Outcome", dbType: DbType.Int32, direction: ParameterDirection.Output);
        await db.ExecuteAsync(new CommandDefinition(
            "sp_SaveProjectPhotoColors", parameters, commandType: CommandType.StoredProcedure, cancellationToken: ct));

        return (Outcome)parameters.Get<int>("Outcome") switch
        {
            Outcome.NotFound => Result<ProjectDto>.Failure(ProjectData.PhotoNotFound),
            Outcome.UnknownPaint => Result<ProjectDto>.Failure(Error.Validation("Colors", "One of the paints does not exist.")),
            _ => Result<ProjectDto>.Success((await ProjectData.GetAsync(db, command.ProjectId, command.UserId, ct))!)
        };
    }
}

public sealed class SaveProjectPhotoColorsEndpoint : IUserEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("/projects/{id:int}/photos/{photoId:int}/colors", async (int id, int photoId, SaveProjectPhotoColorsCommand command, ClaimsPrincipal user,
                IValidator<SaveProjectPhotoColorsCommand> validator, IDbConnection db, CancellationToken ct) =>
            {
                command = command with { ProjectId = id, PhotoId = photoId, UserId = user.UserId() };
                return await validator.ProblemIfInvalidAsync(command, ct)
                    ?? (await SaveProjectPhotoColorsHandler.Handle(command, db, ct)).ToHttpResult();
            })
            .WithName("SaveProjectPhotoColors")
            .WithTags("Projects")
            .WithSummary("Replace the colors picked on a photo of your project (up to 12), each with the paint chosen for it; answers the project")
            .Produces<ProjectDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem();
}

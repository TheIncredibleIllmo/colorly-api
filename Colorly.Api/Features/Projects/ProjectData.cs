using System.Data;
using Colorly.Api.Common.Limits;
using Colorly.Api.Common.ProjectPhotos;
using Colorly.Api.Common.Results;
using Dapper;

namespace Colorly.Api.Features.Projects;

/// <summary>A paint of a step, or of a color on a photo. The names are null when the paint left the catalog.</summary>
public sealed record ProjectStepPaintDto
{
    public required int PaintId { get; init; }
    public string? Name { get; init; }
    public string? NameEs { get; init; }
    public string? Brand { get; init; }
    public string? BrandCode { get; init; }
    public string? HexCode { get; init; }

    /// <summary>In your Existences.</summary>
    public required bool InExistences { get; init; }
}

/// <summary>One step as it is shown: its paints in order, or its recipe. The recipe's name is null when you deleted it.</summary>
public sealed record ProjectStepDto
{
    public required string Stage { get; init; }
    public string? Note { get; init; }
    public required bool IsDone { get; init; }

    public IReadOnlyList<ProjectStepPaintDto> Paints { get; init; } = [];

    public int? RecipeId { get; init; }
    public string? RecipeName { get; init; }
}

/// <summary>A color picked on a photo: where (parts of its width and height, 0 to 1), which, and the paint chosen for it.</summary>
public sealed record ProjectPhotoColorDto(decimal X, decimal Y, string HexCode, ProjectStepPaintDto? Paint);

/// <summary>A photo, read through GET /projects/{id}/photos/{photoId}/{size}. The measures are those of the large size.</summary>
public sealed record ProjectPhotoDto(int Id, int Width, int Height, DateTime CreatedAt, IReadOnlyList<ProjectPhotoColorDto> Colors);

public sealed record ProjectDto(
    int Id, string Name, string? Notes, DateTime CreatedAt, DateTime? UpdatedAt, IReadOnlyList<ProjectStepDto> Steps,
    IReadOnlyList<ProjectPhotoDto> Photos);

/// <summary>Reads and saves a project; shared by the project slices.</summary>
internal static class ProjectData
{
    public static readonly Error NotFound = Error.NotFound("Project.NotFound", "The project does not exist.");

    public static readonly Error PhotoNotFound = Error.NotFound("Photo.NotFound", "The photo does not exist.");

    private sealed record Header(int Id, string Name, string? Notes, DateTime CreatedAt, DateTime? UpdatedAt);

    private sealed record StepRow(short Order, string Stage, string? Note, bool IsDone, int? RecipeId, string? RecipeName);

    private sealed record StepPaintRow(
        short StepOrder, int PaintId, string? Name, string? NameEs, string? Brand, string? BrandCode, string? HexCode, bool InExistences);

    private sealed record PhotoRow(int Id, short Width, short Height, DateTime CreatedAt);

    private sealed record PhotoColorRow(
        int PhotoId, decimal X, decimal Y, string PickedHex, int? PaintId, string? Name, string? NameEs, string? Brand, string? BrandCode, string? HexCode,
        bool InExistences);

    /// <summary>What sp_SaveProject answers in @Outcome.</summary>
    private enum Outcome { Saved = 0, NotFound = 1, LimitReached = 2, UnknownSource = 3 }

    /// <summary>The project, or null if it doesn't exist, was removed, or isn't the caller's.</summary>
    public static async Task<ProjectDto?> GetAsync(IDbConnection db, int id, string userId, CancellationToken ct)
    {
        await using var results = await db.QueryMultipleAsync(new CommandDefinition(
            "sp_GetProject", new { ProjectId = id, UserId = userId },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        if (await results.ReadSingleOrDefaultAsync<Header>() is not { } header)
            return null;

        var steps = (await results.ReadAsync<StepRow>()).ToList();
        var paints = (await results.ReadAsync<StepPaintRow>()).ToLookup(paint => paint.StepOrder);
        var photos = (await results.ReadAsync<PhotoRow>()).ToList();
        var colors = (await results.ReadAsync<PhotoColorRow>()).ToLookup(color => color.PhotoId);
        return new(header.Id, header.Name, header.Notes, Utc(header.CreatedAt), header.UpdatedAt is { } updated ? Utc(updated) : null,
        [
            .. steps.Select(step => new ProjectStepDto
            {
                Stage = step.Stage,
                Note = step.Note,
                IsDone = step.IsDone,
                RecipeId = step.RecipeId,
                RecipeName = step.RecipeName,
                Paints =
                [
                    .. paints[step.Order].Select(paint =>
                        Paint(paint.PaintId, paint.Name, paint.NameEs, paint.Brand, paint.BrandCode, paint.HexCode, paint.InExistences))
                ]
            })
        ],
        [
            .. photos.Select(photo => new ProjectPhotoDto(photo.Id, photo.Width, photo.Height, Utc(photo.CreatedAt),
            [
                .. colors[photo.Id].Select(color => new ProjectPhotoColorDto(color.X, color.Y, color.PickedHex, color.PaintId is { } paintId
                    ? Paint(paintId, color.Name, color.NameEs, color.Brand, color.BrandCode, color.HexCode, color.InExistences)
                    : null))
            ]))
        ]);
    }

    private static ProjectStepPaintDto Paint(
        int id, string? name, string? nameEs, string? brand, string? brandCode, string? hexCode, bool inExistences) => new()
        {
            PaintId = id,
            Name = name,
            NameEs = nameEs,
            Brand = brand,
            BrandCode = brandCode,
            HexCode = hexCode,
            InExistences = inExistences
        };

    /// <summary>
    /// Deletes the stored pictures of a photo, or of the whole project when <paramref name="name"/> is null. The rows are already
    /// gone, so nobody can reach them: a failure is logged for follow-up and does not fail the request.
    /// </summary>
    public static async Task DeletePicturesAsync(
        IProjectPhotoStore store, string userId, int projectId, string? name, ILogger logger, CancellationToken ct)
    {
        try
        {
            await store.DeleteAsync(userId, projectId, name, ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "The photos of project {ProjectId} were removed but their files could not be deleted", projectId);
        }
    }

    /// <summary>Creates the project when <paramref name="id"/> is null, otherwise replaces it, and reads it back.</summary>
    public static async Task<Result<ProjectDto>> SaveAsync(IDbConnection db, ProjectFields fields, int? id, string userId, CancellationToken ct)
    {
        var parameters = fields.ToParameters();
        parameters.Add("UserId", userId);
        parameters.Add("MaxRows", PersonalLimits.Projects);
        parameters.Add("ProjectId", id, DbType.Int32, ParameterDirection.InputOutput);
        parameters.Add("Outcome", dbType: DbType.Int32, direction: ParameterDirection.Output);
        await db.ExecuteAsync(new CommandDefinition(
            "sp_SaveProject", parameters, commandType: CommandType.StoredProcedure, cancellationToken: ct));

        return (Outcome)parameters.Get<int>("Outcome") switch
        {
            Outcome.NotFound => Result<ProjectDto>.Failure(NotFound),
            Outcome.LimitReached => Result<ProjectDto>.Failure(PersonalLimits.Reached("Projects", PersonalLimits.Projects)),
            Outcome.UnknownSource => Result<ProjectDto>.Failure(Error.Validation("Steps", "One of the paints or recipes does not exist.")),
            _ => Result<ProjectDto>.Success((await GetAsync(db, parameters.Get<int>("ProjectId"), userId, ct))!)
        };
    }

    public static DateTime Utc(DateTime stored) => DateTime.SpecifyKind(stored, DateTimeKind.Utc);
}

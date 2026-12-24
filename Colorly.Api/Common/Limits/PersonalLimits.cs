using Colorly.Api.Common.Results;

namespace Colorly.Api.Common.Limits;

/// <summary>
/// The most rows one person can keep, so a script cannot fill the database. Far above real use: the whole catalog is about
/// 2,000 paints. The stored procedures count and refuse; two requests at the same moment may go over by one, which is fine.
/// </summary>
public static class PersonalLimits
{
    public const int Favorites = 5000;
    public const int Existences = 5000;
    public const int Recipes = 500;
    public const int ShoppingList = 500;
    public const int Projects = 100;

    /// <summary>In each project.</summary>
    public const int ProjectPhotos = 6;

    /// <summary>409: the request is right, but the list is full until something is removed.</summary>
    public static Error Reached(string list, int max) =>
        Error.Conflict($"{list}.LimitReached", $"You have reached the maximum of {max}. Remove some to add more.");
}

/// <summary>What the procedures that add a paint to one of the caller's lists answer.</summary>
public sealed record AddToListOutcome
{
    public bool PaintExists { get; init; }
    public bool LimitReached { get; init; }

    public Result<Unit> ToResult(string list, int max) =>
        !PaintExists ? Result<Unit>.Failure(Error.NotFound("Paint.NotFound", "The paint does not exist."))
        : LimitReached ? Result<Unit>.Failure(PersonalLimits.Reached(list, max))
        : Result<Unit>.Success(default);
}

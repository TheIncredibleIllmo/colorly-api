namespace Colorly.Api.Common.Contracts;

/// <summary>A paint ranked against a color, as sp_FindEquivalentPaints returns it.</summary>
public sealed record PaintMatchDto
{
    public required int PaintId { get; init; }
    public required string Brand { get; init; }
    public string? Category { get; init; }
    public required string Name { get; init; }
    public required string HexCode { get; init; }
    public required bool IsDiscontinued { get; init; }
    public required double DeltaE { get; init; }
    public required int Confidence { get; init; }

    /// <summary>Imperceptible, ExcellentMatch, GoodMatch or PoorMatch.</summary>
    public required string MatchQuality { get; init; }

    /// <summary>Null when the caller is not signed in, and where the route does not say (converting a recipe).</summary>
    public bool? IsFavorite { get; init; }

    /// <summary>In the caller's Existences. Null in the same cases as IsFavorite.</summary>
    public bool? InExistences { get; init; }
}

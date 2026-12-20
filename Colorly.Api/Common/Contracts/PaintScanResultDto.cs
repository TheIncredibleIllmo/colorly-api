namespace Colorly.Api.Common.Contracts;

/// <summary>A paint found by the Existences scanner, with whether the caller already owns it.</summary>
public sealed record PaintScanResultDto : PaintDto
{
    public required bool IsInInventory { get; init; }

    /// <summary>How many pots of it the caller owns; 0 when none (or when not signed in).</summary>
    public int Quantity { get; init; }

    /// <summary>The size of the bottle that was scanned or whose printed code matched; null when not known or when the paint itself matched.</summary>
    public decimal? MatchedVolumeMl { get; init; }

    /// <summary>The code printed on that bottle when it differs from the paint's BrandCode.</summary>
    public string? MatchedPackageCode { get; init; }
}

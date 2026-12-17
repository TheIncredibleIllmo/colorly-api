namespace Colorly.Api.Common.Contracts;

/// <summary>A paint found by the Existences scanner, with whether the caller already owns it.</summary>
public sealed record PaintScanResultDto : PaintDto
{
    public required bool IsInInventory { get; init; }
}

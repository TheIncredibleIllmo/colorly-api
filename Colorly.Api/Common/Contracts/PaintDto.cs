namespace Colorly.Api.Common.Contracts;

public record PaintDto
{
    public required int Id { get; init; }
    public required int BrandId { get; init; }
    public required string Brand { get; init; }
    public required string Name { get; init; }
    public string? BrandCode { get; init; }
    public string? Barcode { get; init; }
    /// <summary>The brand's range, such as Model Color or Base. Not the finish.</summary>
    public string? Category { get; init; }
    public string? Finish { get; init; }
    public required string HexCode { get; init; }
    public required short RgbR { get; init; }
    public required short RgbG { get; init; }
    public required short RgbB { get; init; }
    public short? ReleasedYear { get; init; }
    public required bool IsDiscontinued { get; init; }
}

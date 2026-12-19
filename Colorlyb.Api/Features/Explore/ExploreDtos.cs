namespace Colorlyb.Api.Features.Explore;

/// <summary>A brand tile on the first Explore level.</summary>
public sealed record ExploreBrandDto
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required string Slug { get; init; }
    public string? LogoUrl { get; init; }

    /// <summary>Active paints of the brand, with or without a category.</summary>
    public required int PaintCount { get; init; }
    public required int CategoryCount { get; init; }
}

/// <summary>A category tile (the brand's range, such as Model Color) on the second Explore level.</summary>
public sealed record ExploreCategoryDto
{
    public required string Name { get; init; }
    public required int PaintCount { get; init; }

    /// <summary>Up to five hex colors to paint the tile with, in the brand's own order.</summary>
    public required IReadOnlyList<string> SampleHexCodes { get; init; }
}

public sealed record ExploreBrandPageDto(ExploreBrandDto Brand, IReadOnlyList<ExploreCategoryDto> Categories);

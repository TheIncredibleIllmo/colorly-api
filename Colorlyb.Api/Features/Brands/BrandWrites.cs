using System.Data;
using System.Globalization;
using System.Text;
using Colorlyb.Api.Common.Caching;
using Colorlyb.Api.Common.Results;
using Colorlyb.Core.Search;
using Dapper;
using FluentValidation;

namespace Colorlyb.Api.Features.Brands;

/// <summary>A brand as an Admin edits it: retired ones (IsActive false) included.</summary>
public sealed record BrandAdminDto
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required string Slug { get; init; }
    public string? LogoUrl { get; init; }
    public required bool IsActive { get; init; }
}

/// <summary>What create and edit both take. Slug blank means "from the name".</summary>
public abstract record BrandFields
{
    public required string Name { get; init; }
    public string? Slug { get; init; }

    /// <summary>An https address of a logo hosted elsewhere; an uploaded logo sets it too. Null for none.</summary>
    public string? LogoUrl { get; init; }

    public string SlugOrFromName => string.IsNullOrWhiteSpace(Slug) ? BrandSlugs.FromName(Name) : Slug.Trim();
}

public abstract class BrandFieldsValidator<T> : AbstractValidator<T> where T : BrandFields
{
    protected BrandFieldsValidator()
    {
        RuleFor(brand => brand.Name).Must(name => !string.IsNullOrWhiteSpace(name)).WithMessage("The name is required.")
            .MaximumLength(64);
        RuleFor(brand => brand.SlugOrFromName).Must(BrandSlugs.IsValid).OverridePropertyName("slug")
            .WithMessage("The slug is 1 to 64 lowercase letters, digits and single hyphens (green-stuff-world).");
        RuleFor(brand => brand.LogoUrl!).MaximumLength(256)
            .Must(url => Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
            .WithMessage("The logo address must be an https URL.")
            .When(brand => brand.LogoUrl is not null);
    }
}

public static class BrandSlugs
{
    /// <summary>"Green Stuff World" → "green-stuff-world"; accents dropped ("Pintura Ñ" → "pintura-n").</summary>
    public static string FromName(string? name)
    {
        var slug = new StringBuilder();
        foreach (var c in (name ?? "").Trim().Normalize(NormalizationForm.FormD))
        {
            if (char.IsAsciiLetterOrDigit(c))
                slug.Append(char.ToLowerInvariant(c));
            else if (char.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && slug.Length > 0 && slug[^1] != '-')
                slug.Append('-');
        }
        return slug.ToString().TrimEnd('-');
    }

    public static bool IsValid(string? slug) =>
        slug is { Length: > 0 and <= 64 }
        && slug.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-')
        && slug[0] != '-' && slug[^1] != '-' && !slug.Contains("--", StringComparison.Ordinal);
}

/// <summary>Runs a brand write procedure, refreshes what shows the brand, and reads it back; shared by create and edit.</summary>
internal static class BrandWrites
{
    private sealed record Written(string Outcome, int? BrandId);

    public static async Task<Result<BrandAdminDto>> SaveAsync(
        IDbConnection db, ICatalogCache cache, IPaintSearch search, string procedure, object parameters, CancellationToken ct)
    {
        int brandId;
        IReadOnlyCollection<int> renamedPaints;
        await using (var results = await db.QueryMultipleAsync(new CommandDefinition(
            procedure, parameters, commandType: CommandType.StoredProcedure, cancellationToken: ct)))
        {
            var written = await results.ReadSingleAsync<Written>();
            if (written.Outcome != "Ok")
                return Result<BrandAdminDto>.Failure(ToError(written.Outcome));

            brandId = written.BrandId!.Value;
            renamedPaints = results.IsConsumed ? [] : [.. await results.ReadAsync<int>()];
        }

        // Explore and the paint lists show the brand's name and logo.
        await cache.InvalidateAsync(ct);
        // Each search document carries the brand name. A failure here is logged by the search, not returned.
        if (renamedPaints.Count > 0)
            await search.SyncAsync(renamedPaints, ct);

        return Result<BrandAdminDto>.Success(await GetAsync(db, brandId, ct)
            ?? throw new InvalidOperationException($"Brand {brandId} was saved but cannot be read back."));
    }

    public static Task<BrandAdminDto?> GetAsync(IDbConnection db, int brandId, CancellationToken ct) =>
        db.QuerySingleOrDefaultAsync<BrandAdminDto>(new CommandDefinition(
            "sp_GetBrandById", new { BrandId = brandId }, commandType: CommandType.StoredProcedure, cancellationToken: ct));

    public static readonly Error NotFound = Error.NotFound("Brand.NotFound", "The brand does not exist.");

    private static Error ToError(string outcome) => outcome switch
    {
        "NotFound" => NotFound,
        "NameTaken" => Error.Conflict("Brand.NameTaken", "Another brand already has this name."),
        "SlugTaken" => Error.Conflict("Brand.SlugTaken", "Another brand already has this slug."),
        _ => throw new InvalidOperationException($"Unexpected outcome '{outcome}'.")
    };
}

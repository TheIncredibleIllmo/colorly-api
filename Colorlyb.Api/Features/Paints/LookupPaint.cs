using System.Data;
using System.Security.Claims;
using Colorlyb.Api.Common.Contracts;
using Colorlyb.Api.Common.Cqrs;
using Colorlyb.Api.Common.Endpoints;
using Colorlyb.Api.Common.Extensions;
using Colorlyb.Api.Common.Identity;
using Colorlyb.Api.Common.Results;
using Colorlyb.Core;
using Dapper;
using FluentValidation;

namespace Colorlyb.Api.Features.Paints;

/// <summary>Exactly one mode: a barcode, or a brand and the code printed on its pots. UserId is null for anonymous calls.</summary>
public sealed record LookupPaintQuery(string? Barcode, int? BrandId, string? Code, string? UserId) : IQuery;

public sealed class LookupPaintValidator : AbstractValidator<LookupPaintQuery>
{
    public LookupPaintValidator()
    {
        RuleFor(query => query)
            .Must(query => string.IsNullOrWhiteSpace(query.Barcode) != (query.BrandId is null && string.IsNullOrWhiteSpace(query.Code)))
            .WithName("Lookup")
            .WithMessage("Give either 'barcode', or 'brandId' and 'code'.");

        When(query => !string.IsNullOrWhiteSpace(query.Barcode), () =>
            RuleFor(query => query.Barcode)
                .Must(barcode => Gtin.Normalize(barcode!.Trim()) is not null)
                .WithMessage("Barcode must be a valid EAN-13, EAN-8, UPC-A or UPC-E code."));

        When(query => query.BrandId is not null || !string.IsNullOrWhiteSpace(query.Code), () =>
        {
            RuleFor(query => query.BrandId).NotNull().GreaterThan(0);
            RuleFor(query => query.Code)
                .Must(code => BrandCodes.Normalize(code) is not null)
                .WithMessage($"Code must have letters or digits, up to {BrandCodes.MaxLength} characters.");
        });
    }
}

public static class LookupPaintHandler
{
    public static async Task<Result<IReadOnlyList<PaintScanResultDto>>> Handle(
        LookupPaintQuery query, IDbConnection db, ILogger<LookupPaintQuery> logger, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(query.Barcode))
        {
            var barcode = Gtin.Normalize(query.Barcode.Trim())!;
            var paint = await db.QuerySingleOrDefaultAsync<PaintScanResultDto>(new CommandDefinition(
                "sp_FindPaintByBarcode", new { Barcode = barcode, query.UserId },
                commandType: CommandType.StoredProcedure, cancellationToken: ct));

            if (paint is not null)
                return Result<IReadOnlyList<PaintScanResultDto>>.Success([paint]);

            // The code only, never the user: an Admin reads these to see which barcodes the catalog is missing.
            logger.LogInformation("UnknownBarcodeScanned {Barcode}", barcode);
            return Result<IReadOnlyList<PaintScanResultDto>>.Failure(
                Error.NotFound("Barcode.Unknown", "The catalog does not know this barcode."));
        }

        return Result<IReadOnlyList<PaintScanResultDto>>.Success(
            await PaintsByBrandCode.FindAsync(db, [BrandCodes.Normalize(query.Code)!], query.BrandId, preferredBrandId: null, query.UserId, ct));
    }
}

/// <summary>Shared by manual entry and the photo, which differ only in where the codes come from.</summary>
internal static class PaintsByBrandCode
{
    public static async Task<IReadOnlyList<PaintScanResultDto>> FindAsync(
        IDbConnection db, IReadOnlyList<string> codes, int? brandId, int? preferredBrandId, string? userId, CancellationToken ct)
    {
        if (codes.Count == 0)
            return [];

        var table = new DataTable();
        table.Columns.Add("Code", typeof(string));
        foreach (var code in codes)
            table.Rows.Add(code);

        var found = await db.QueryAsync<PaintScanResultDto>(new CommandDefinition(
            "sp_FindPaintsByBrandCode",
            new
            {
                Codes = table.AsTableValuedParameter("dbo.CodeListTableType"),
                BrandId = brandId,
                PreferredBrandId = preferredBrandId,
                UserId = userId
            },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));
        return [.. found];
    }
}

public sealed class LookupPaintEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/paints/lookup", async (
                ClaimsPrincipal user, IValidator<LookupPaintQuery> validator, IDbConnection db, ILogger<LookupPaintQuery> logger,
                CancellationToken ct, string? barcode, int? brandId, string? code) =>
            {
                // Anyone can look up catalog data; a signed-in caller also learns what they already own.
                var userId = user.IsSignedInUser() ? user.UserId() : null;
                var query = new LookupPaintQuery(barcode, brandId, code, userId);
                return await validator.ProblemIfInvalidAsync(query, ct)
                    ?? (await LookupPaintHandler.Handle(query, db, logger, ct)).ToHttpResult();
            })
            .WithName("LookupPaint")
            .WithTags("Paints")
            .WithSummary("Find a paint by barcode, or paints by brand code")
            .Produces<IReadOnlyList<PaintScanResultDto>>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);
}

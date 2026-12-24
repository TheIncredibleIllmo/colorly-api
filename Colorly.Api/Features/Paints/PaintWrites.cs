using System.Data;
using Colorly.Api.Common.Caching;
using Colorly.Api.Common.Contracts;
using Colorly.Api.Common.Results;
using Colorly.Core.Search;
using Dapper;

namespace Colorly.Api.Features.Paints;

/// <summary>Runs a paint write procedure and reads back the saved paint; shared by create and edit.</summary>
internal static class PaintWrites
{
    private sealed record Written(string Outcome, int? PaintId);

    public static async Task<Result<PaintWithPackagesDto>> SaveAsync(IDbConnection db, ICatalogCache cache, IPaintSearch search, string procedure, DynamicParameters parameters, CancellationToken ct)
    {
        var written = await db.QuerySingleAsync<Written>(new CommandDefinition(
            procedure, parameters, commandType: CommandType.StoredProcedure, cancellationToken: ct));

        if (written.Outcome != "Ok")
            return Result<PaintWithPackagesDto>.Failure(ToError(written.Outcome));

        // Explore pages and counts include this paint now (or no longer do).
        await cache.InvalidateAsync(ct);

        // The index follows SQL Server, which already has the change. A failure here is logged, not returned.
        await search.SyncAsync([written.PaintId!.Value], ct);

        var paint = await db.QuerySingleAsync<PaintWithPackagesDto>(new CommandDefinition(
            "sp_GetPaintById", new { written.PaintId }, commandType: CommandType.StoredProcedure, cancellationToken: ct));
        return Result<PaintWithPackagesDto>.Success(await WithPackagesAsync(paint, db, ct));
    }

    /// <summary>The paint with its bottles and the other barcodes they have carried.</summary>
    public static async Task<T> WithPackagesAsync<T>(T paint, IDbConnection db, CancellationToken ct) where T : PaintWithPackagesDto
    {
        await using var results = await db.QueryMultipleAsync(new CommandDefinition(
            "sp_ListPaintPackages", new { PaintId = paint.Id }, commandType: CommandType.StoredProcedure, cancellationToken: ct));
        return (T)(paint with
        {
            Packages = [.. await results.ReadAsync<PaintPackageDto>()],
            OtherBarcodes = [.. await results.ReadAsync<string>()]
        });
    }

    private static Error ToError(string outcome) => outcome switch
    {
        "PaintNotFound" => Error.NotFound("Paint.NotFound", "The paint does not exist."),
        "BrandNotFound" => Error.Validation("BrandId", "The brand does not exist."),
        "DuplicateBrandCode" => Error.Conflict("Paint.DuplicateBrandCode", "This brand already has a paint with that code."),
        "DuplicateBarcode" => Error.Conflict("Paint.DuplicateBarcode", "Another paint already has a package with that barcode."),
        "DuplicateName" => Error.Conflict("Paint.DuplicateName", "This brand already has a paint with that name."),
        _ => throw new InvalidOperationException($"Unknown outcome '{outcome}'.")
    };
}

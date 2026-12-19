using System.Data;
using Colorlyb.Api.Common.Caching;
using Colorlyb.Api.Common.Contracts;
using Colorlyb.Api.Common.Results;
using Colorlyb.Core.Search;
using Dapper;

namespace Colorlyb.Api.Features.Paints;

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
        return Result<PaintWithPackagesDto>.Success(paint with { Packages = await ListPackagesAsync(db, paint.Id, ct) });
    }

    public static async Task<IReadOnlyList<PaintPackageDto>> ListPackagesAsync(IDbConnection db, int paintId, CancellationToken ct) =>
        [.. await db.QueryAsync<PaintPackageDto>(new CommandDefinition(
            "sp_ListPaintPackages", new { PaintId = paintId }, commandType: CommandType.StoredProcedure, cancellationToken: ct))];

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

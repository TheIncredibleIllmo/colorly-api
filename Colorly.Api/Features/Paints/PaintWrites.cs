using System.Data;
using Colorly.Api.Common.Caching;
using Colorly.Api.Common.Contracts;
using Colorly.Api.Common.Results;
using Dapper;

namespace Colorly.Api.Features.Paints;

/// <summary>Runs a paint write procedure and reads back the saved paint; shared by create and edit.</summary>
internal static class PaintWrites
{
    private sealed record Written(string Outcome, int? PaintId);

    public static async Task<Result<PaintDto>> SaveAsync(IDbConnection db, ICatalogCache cache, string procedure, DynamicParameters parameters, CancellationToken ct)
    {
        var written = await db.QuerySingleAsync<Written>(new CommandDefinition(
            procedure, parameters, commandType: CommandType.StoredProcedure, cancellationToken: ct));

        if (written.Outcome != "Ok")
            return Result<PaintDto>.Failure(ToError(written.Outcome));

        // Explore pages and counts include this paint now (or no longer do).
        await cache.InvalidateAsync(ct);

        return Result<PaintDto>.Success(await db.QuerySingleAsync<PaintDto>(new CommandDefinition(
            "sp_GetPaintById", new { written.PaintId }, commandType: CommandType.StoredProcedure, cancellationToken: ct)));
    }

    private static Error ToError(string outcome) => outcome switch
    {
        "PaintNotFound" => Error.NotFound("Paint.NotFound", "The paint does not exist."),
        "BrandNotFound" => Error.Validation("BrandId", "The brand does not exist."),
        "DuplicateBrandCode" => Error.Conflict("Paint.DuplicateBrandCode", "This brand already has a paint with that code."),
        "DuplicateBarcode" => Error.Conflict("Paint.DuplicateBarcode", "Another paint already has that barcode."),
        "DuplicateName" => Error.Conflict("Paint.DuplicateName", "This brand already has a paint with that name."),
        _ => throw new InvalidOperationException($"Unknown outcome '{outcome}'.")
    };
}

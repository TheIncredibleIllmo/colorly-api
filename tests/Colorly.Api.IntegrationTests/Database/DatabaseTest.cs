using System.Data;
using Microsoft.Data.SqlClient;

namespace Colorly.Api.IntegrationTests.Database;

/// <summary>Empties the database before each test. Procedures are called as the app calls them.</summary>
public abstract class DatabaseTest(DatabaseFixture database) : IAsyncLifetime
{
    protected SqlConnection Admin { get; } = new(database.AdminConnectionString);
    protected SqlConnection App { get; } = new(database.AppConnectionString);

    public virtual async ValueTask InitializeAsync()
    {
        await Admin.OpenAsync();
        await App.OpenAsync();
        // Order follows the foreign keys. Brands is seeded reference data (V4): it is put back as seeded, and brands a
        // test added are removed.
        await Admin.ExecuteAsync("""
            DELETE FROM AdminAuditLog;
            DELETE FROM PaintOtherBarcodes;
            DELETE FROM CatalogImportChanges;
            DELETE FROM CatalogImportRows;
            DELETE FROM CatalogImports;
            DELETE FROM PaintEquivalencies;
            DELETE FROM ProjectStepPaints;
            DELETE FROM ProjectPhotoColors;
            DELETE FROM ProjectPhotos;
            DELETE FROM ProjectSteps;
            DELETE FROM Projects;
            DELETE FROM ShoppingListItems;
            DELETE FROM RecipeIngredients;
            DELETE FROM PaintRecipes;
            DELETE FROM UserFavorites;
            DELETE FROM UserPaintInventory;
            DELETE FROM PaintPackages;
            DELETE FROM Paints;
            DELETE FROM Users;
            DELETE FROM Brands WHERE Id > 5; -- V4 seeds ids 1 to 5 in a new database, V21 the next
            UPDATE b SET Name = seed.Name, Slug = seed.Slug, LogoUrl = NULL, IsActive = 1, IsDeleted = 0
            FROM Brands b
            JOIN (VALUES (1, N'Vallejo', N'vallejo'), (2, N'AK', N'ak'), (3, N'Monument', N'monument'),
                         (4, N'Citadel', N'citadel'), (5, N'Green Stuff World', N'green-stuff-world')) seed (Id, Name, Slug)
              ON seed.Id = b.Id;
            """);
    }

    public virtual async ValueTask DisposeAsync()
    {
        await App.DisposeAsync();
        await Admin.DisposeAsync();
    }

    protected List<dynamic> Query(string procedure, object? args = null) =>
        App.Query(procedure, args, commandType: CommandType.StoredProcedure).ToList();

    protected void Execute(string procedure, object? args = null) =>
        App.Execute(procedure, args, commandType: CommandType.StoredProcedure);

    protected SqlMapper.GridReader QueryMultiple(string procedure, object args) =>
        App.QueryMultiple(procedure, args, commandType: CommandType.StoredProcedure);

    protected int Count(string fromAndWhere) => Admin.ExecuteScalar<int>($"SELECT COUNT(*) FROM {fromAndWhere}");

    protected int BrandId(string slug) => Admin.ExecuteScalar<int>("SELECT Id FROM Brands WHERE Slug = @slug", new { slug });

    protected void AddUser(string id, string? email = null, string? name = null) =>
        Execute("sp_UpsertUser", new { UserId = id, Email = email, DisplayName = name ?? id });

    protected int UpsertPaint(int brandId, string name, (int R, int G, int B) rgb,
        string? code = null, string? barcode = null, string? finish = null, string? category = null,
        decimal? volumeMl = null, string? packageCode = null, bool barcodeDerived = false)
    {
        var lab = Admin.QuerySingle("SELECT * FROM dbo.fn_RGBtoLAB(@R, @G, @B)", new { rgb.R, rgb.G, rgb.B });
        return (int)Query("sp_UpsertPaint", new
        {
            BrandId = brandId,
            Name = name,
            RgbR = (short)rgb.R,
            RgbG = (short)rgb.G,
            RgbB = (short)rgb.B,
            L = Math.Round((decimal)(double)lab.L, 2),
            A = Math.Round((decimal)(double)lab.A, 2),
            B = Math.Round((decimal)(double)lab.B, 2),
            HexCode = $"#{rgb.R:X2}{rgb.G:X2}{rgb.B:X2}",
            BrandCode = code,
            VolumeMl = volumeMl,
            PackageCode = packageCode,
            Barcode = barcode,
            BarcodeDerived = barcodeDerived,
            Finish = finish,
            Category = category
        }).Single().PaintId;
    }

    protected static int SqlError(Action action) => Assert.Throws<SqlException>(action).Number;
}

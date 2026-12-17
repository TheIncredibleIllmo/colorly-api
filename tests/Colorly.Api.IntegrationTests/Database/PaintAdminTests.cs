namespace Colorly.Api.IntegrationTests.Database;

public sealed class PaintAdminTests(DatabaseFixture database) : DatabaseTest(database)
{
    private dynamic Save(string procedure, string name, int? paintId = null, string? code = null, int? brandId = null)
    {
        var parameters = new DynamicParameters(new
        {
            BrandId = brandId ?? BrandId("citadel"),
            Name = name,
            RgbR = 255,
            RgbG = 255,
            RgbB = 255,
            HexCode = "#FFFFFF",
            BrandCode = code
        });
        if (paintId is not null)
        {
            parameters.Add("PaintId", paintId);
            parameters.Add("IsDiscontinued", true);
        }
        return Query(procedure, parameters).Single();
    }

    [Fact]
    public void sp_CreatePaint_inserts_once_and_reports_why_it_did_not()
    {
        var created = Save("sp_CreatePaint", "White", code: "1");

        Assert.Equal("Ok", (string)created.Outcome);
        Assert.Equal(100m, Admin.ExecuteScalar<decimal>("SELECT LabL FROM Paints WHERE Id = @Id", new { Id = (int)created.PaintId }));
        Assert.Equal("DuplicateBrandCode", (string)Save("sp_CreatePaint", "Other", code: "1").Outcome);
        Assert.Equal("BrandNotFound", (string)Save("sp_CreatePaint", "Other", brandId: -1).Outcome);
        Assert.Equal(1, Count("Paints"));
    }

    [Fact]
    public void sp_UpdatePaint_leaves_a_removed_paint_alone()
    {
        var id = (int)Save("sp_CreatePaint", "White").PaintId;
        Admin.Execute("UPDATE Paints SET IsDeleted = 1");

        Assert.Equal("PaintNotFound", (string)Save("sp_UpdatePaint", "Changed", paintId: id).Outcome);
        Assert.Equal(1, Count("Paints WHERE Name = 'White' AND IsDeleted = 1"));
    }
}

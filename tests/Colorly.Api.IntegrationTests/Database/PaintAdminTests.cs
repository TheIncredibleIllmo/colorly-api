namespace Colorly.Api.IntegrationTests.Database;

public sealed class PaintAdminTests(DatabaseFixture database) : DatabaseTest(database)
{
    private dynamic Save(string procedure, string name, int? paintId = null, string? code = null, int? brandId = null, string? category = null)
    {
        var parameters = new DynamicParameters(new
        {
            BrandId = brandId ?? BrandId("citadel"),
            Name = name,
            RgbR = 255,
            RgbG = 255,
            RgbB = 255,
            HexCode = "#FFFFFF",
            BrandCode = code,
            Category = category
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

    [Fact]
    public void Without_a_code_the_same_name_is_a_duplicate_only_within_a_category()
    {
        Assert.Equal("Ok", (string)Save("sp_CreatePaint", "White", category: "Base").Outcome);
        Assert.Equal("Ok", (string)Save("sp_CreatePaint", "White", category: "Layer").Outcome);
        Assert.Equal("Ok", (string)Save("sp_CreatePaint", "White").Outcome);
        Assert.Equal("DuplicateName", (string)Save("sp_CreatePaint", "White", category: "base").Outcome);
        Assert.Equal("DuplicateName", (string)Save("sp_CreatePaint", "White").Outcome);
        Assert.Equal(3, Count("Paints"));
    }

    [Fact]
    public void sp_UpdatePaint_replaces_the_category_and_a_blank_clears_it()
    {
        var id = (int)Save("sp_CreatePaint", "White", category: "Base").PaintId;
        Assert.Equal(1, Count("Paints WHERE Category = 'Base'"));

        Save("sp_UpdatePaint", "White", paintId: id, category: "Layer");
        Assert.Equal(1, Count("Paints WHERE Category = 'Layer'"));

        Save("sp_UpdatePaint", "White", paintId: id);
        Assert.Equal(1, Count("Paints WHERE Category IS NULL"));
    }

    [Fact]
    public void sp_UpdatePaint_refuses_a_name_another_paint_has_in_the_same_category()
    {
        Save("sp_CreatePaint", "White", category: "Base");
        var layer = (int)Save("sp_CreatePaint", "White", category: "Layer").PaintId;

        Assert.Equal("DuplicateName", (string)Save("sp_UpdatePaint", "White", paintId: layer, category: "Base").Outcome);
        Assert.Equal("Ok", (string)Save("sp_UpdatePaint", "White", paintId: layer, category: "Shade").Outcome);
    }

    [Fact]
    public void Deleting_paints_marks_each_once_and_reports_the_rest()
    {
        var paint = UpsertPaint(BrandId("citadel"), "Procedure One", (154, 17, 21), code: "21-90", barcode: "8429551709811");

        using var results = QueryMultiple("sp_DeletePaints", new { PaintIdsJson = $"[{paint}, {paint}, 999999]" });

        Assert.Equal([paint], results.Read<int>().ToList());
        Assert.Equal([999999], results.Read<int>().ToList());
        Assert.Equal(1, Count($"Paints WHERE Id = {paint} AND IsDeleted = 1"));
        Assert.Equal(0, Count($"vw_ActivePaints WHERE Id = {paint}"));
    }
}

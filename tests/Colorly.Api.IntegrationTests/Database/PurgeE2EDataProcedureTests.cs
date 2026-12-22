namespace Colorly.Api.IntegrationTests.Database;

public sealed class PurgeE2EDataProcedureTests(DatabaseFixture database) : DatabaseTest(database)
{
    [Fact]
    public void Purge_removes_e2e_rows_and_preserves_real_rows()
    {
        AddUser("real-user-1");
        AddUser("e2e-user-1");
        var realPaint = UpsertPaint(BrandId("vallejo"), "Bloody Red", (154, 17, 21), code: "70.951");
        var testPaint = UpsertPaint(BrandId("vallejo"), "Test Paint", (10, 20, 30), code: "E2E-1-0", category: "E2E 1");

        var row = Query("sp_PurgeE2EData").Single();

        Assert.Equal(1, (int)row.Users);
        Assert.Equal(0, (int)row.Brands);
        Assert.Equal(1, (int)row.Paints);
        Assert.Equal(0, (int)row.Imports);
        Assert.Equal(0, (int)row.Recipes);
        Assert.Equal(1, Count("Users WHERE Id = 'real-user-1'"));
        Assert.Equal(1, Count($"Paints WHERE Id = {realPaint}"));
        Assert.Equal(0, Count($"Paints WHERE Id = {testPaint}"));
    }
}

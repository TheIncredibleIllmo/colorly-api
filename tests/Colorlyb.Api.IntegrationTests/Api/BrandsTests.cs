using System.Net;
using System.Net.Http.Json;
using Colorlyb.Api.Features.Brands;
using Colorlyb.Api.IntegrationTests.Database;

namespace Colorlyb.Api.IntegrationTests.Api;

public sealed class BrandsTests(DatabaseFixture database) : DatabaseTest(database)
{
    private readonly DatabaseFixture _database = database;

    [Fact]
    public async Task Lists_active_brands_by_name()
    {
        await Admin.ExecuteAsync("""
            UPDATE Brands SET IsActive = 0 WHERE Id = (SELECT MIN(Id) FROM Brands);
            UPDATE Brands SET IsDeleted = 1 WHERE Id = (SELECT MAX(Id) FROM Brands);
            """);
        var expected = (await Admin.QueryAsync<string>(
            "SELECT Name FROM Brands WHERE IsActive = 1 AND IsDeleted = 0 ORDER BY Name")).ToList();
        await using var api = ApiFactory.Create(_database.AppConnectionString);
        using var client = api.CreateClient();

        using var response = await client.GetAsync("/api/v1/brands", TestContext.Current.CancellationToken);
        var brands = await response.Content.ReadFromJsonAsync<List<BrandDto>>(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(3, expected.Count); // five are seeded
        Assert.Equal(expected, brands!.Select(brand => brand.Name));
        Assert.All(brands!, brand => Assert.NotEmpty(brand.Slug));
        Assert.Equal("1.0", Assert.Single(response.Headers.GetValues("api-supported-versions")));
    }

    [Fact]
    public async Task A_database_outage_returns_a_problem_without_details()
    {
        await using var api = ApiFactory.Create(ApiFactory.Unreachable);
        using var client = api.CreateClient();

        using var response = await client.GetAsync("/api/v1/brands", TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("An unexpected error occurred.", body);
        Assert.DoesNotContain("Sql", body);
    }
}

using System.Net;
using System.Net.Http.Json;
using Colorlyb.Api.IntegrationTests.Database;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Colorlyb.Api.IntegrationTests.Api;

public sealed class BrandCategoriesTests(DatabaseFixture database) : DatabaseTest(database)
{
    private readonly DatabaseFixture _database = database;
    private WebApplicationFactory<Program> _api = null!;
    private HttpClient _client = null!;
    private int _vallejo, _citadel;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _api = ApiFactory.Create(_database.AppConnectionString, "Production");
        _client = _api.CreateClient();
        (_vallejo, _citadel) = (BrandId("vallejo"), BrandId("citadel"));
    }

    private async Task<(HttpStatusCode Status, string[] Categories)> GetAsync(int brandId)
    {
        using var response = await _client.GetAsync($"/api/v1/brands/{brandId}/categories", Ct);
        return (response.StatusCode, response.IsSuccessStatusCode ? (await response.Content.ReadFromJsonAsync<string[]>(Ct))! : []);
    }

    [Fact]
    public async Task Lists_each_category_of_the_brand_once_in_order_to_anyone()
    {
        UpsertPaint(_vallejo, "White", (255, 255, 255), "70.951", category: "Model Color");
        UpsertPaint(_vallejo, "Black", (0, 0, 0), "70.950", category: "Model Color");
        UpsertPaint(_vallejo, "Red", (200, 0, 0), "72.001", category: "Game Color");
        UpsertPaint(_vallejo, "Clear", (250, 250, 250), "72.002", category: "Inks");
        UpsertPaint(_vallejo, "Plain", (1, 2, 3), "99.1");                              // no category
        UpsertPaint(_citadel, "Mephiston Red", (154, 17, 21), "21-03", category: "Base"); // another brand

        var (status, categories) = await GetAsync(_vallejo);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(["Game Color", "Inks", "Model Color"], categories);
        Assert.Equal(["Base"], (await GetAsync(_citadel)).Categories);
    }

    [Fact]
    public async Task A_category_only_removed_paints_have_is_not_listed()
    {
        var gone = UpsertPaint(_vallejo, "Old", (1, 1, 1), "1", category: "Retired Range");
        UpsertPaint(_vallejo, "New", (2, 2, 2), "2", category: "Model Color");
        Admin.Execute($"UPDATE Paints SET IsDeleted = 1 WHERE Id = {gone}");

        Assert.Equal(["Model Color"], (await GetAsync(_vallejo)).Categories);
    }

    [Fact]
    public async Task A_brand_without_categories_is_an_empty_list_and_a_retired_brand_still_lists_its_own()
    {
        var (status, none) = await GetAsync(_citadel);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Empty(none);

        UpsertPaint(_vallejo, "White", (255, 255, 255), "70.951", category: "Model Color");
        Admin.Execute($"UPDATE Brands SET IsActive = 0 WHERE Id = {_vallejo}");

        Assert.Equal(["Model Color"], (await GetAsync(_vallejo)).Categories);
    }

    [Fact]
    public async Task An_unknown_brand_is_404() =>
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(999999)).Status);

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task A_brand_id_below_1_is_400(int brandId) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await GetAsync(brandId)).Status);

    [Fact]
    public async Task What_it_lists_is_what_the_paint_filter_accepts()
    {
        UpsertPaint(_vallejo, "White", (255, 255, 255), "70.951", category: "Model Color");

        var (_, categories) = await GetAsync(_vallejo);
        using var response = await _client.GetAsync($"/api/v1/paints?brand=Vallejo&category={Uri.EscapeDataString(categories[0])}", Ct);
        var page = await response.Content.ReadFromJsonAsync<Colorlyb.Api.Features.Paints.PaginatedPaints>(Ct);

        Assert.Equal(1, page!.Total);
    }
}

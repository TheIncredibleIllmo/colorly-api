using System.Net;
using System.Net.Http.Json;
using Colorly.Api.Features.Paints;
using Colorly.Api.IntegrationTests.Database;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Colorly.Api.IntegrationTests.Api;

/// <summary>Admin soft delete of paints: the row stays, and no list, lookup or edit shows it again.</summary>
public sealed class DeletePaintsTests(DatabaseFixture database) : DatabaseTest(database)
{
    private readonly DatabaseFixture _database = database;
    private WebApplicationFactory<Program> _api = null!;
    private HttpClient _client = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _api = ApiFactory.Create(_database.AppConnectionString);
        _client = _api.CreateClient().SignInAsAdmin();
    }

    private int Vallejo(string name, string code, string barcode) =>
        UpsertPaint(BrandId("vallejo"), name, (154, 17, 21), code: code, barcode: barcode);

    private bool IsDeletedInDb(int id) => Count($"Paints WHERE Id = {id} AND IsDeleted = 1") == 1;

    [Fact]
    public async Task Deleting_a_paint_hides_it_everywhere_but_keeps_the_row()
    {
        var id = Vallejo("Bloody Red", "70.951", "8429551709514");
        AddUser("painter-delete-1");
        using var favorite = _api.CreateClient().SignInAs("painter-delete-1");
        await favorite.PutAsync($"/api/v1/users/me/favorite-paints/{id}", null, Ct);

        using var response = await _client.DeleteAsync($"/api/v1/admin/paints/{id}", Ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.True(IsDeletedInDb(id));
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/v1/paints/{id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/api/v1/paints/lookup?barcode=8429551709514", Ct)).StatusCode);
        var edit = new Dictionary<string, object?>
        {
            ["brandId"] = BrandId("vallejo"),
            ["name"] = "Back",
            ["rgbR"] = 154,
            ["rgbG"] = 17,
            ["rgbB"] = 21,
            ["hexCode"] = "#9a1115",
            ["brandCode"] = "70.951",
            ["isDiscontinued"] = false,
            ["packages"] = null,
        };
        using var edited = await _client.PutAsJsonAsync($"/api/v1/paints/{id}", edit, Ct);
        Assert.Equal(HttpStatusCode.NotFound, edited.StatusCode);

        var list = await _client.GetFromJsonAsync<PaginatedPaints>("/api/v1/paints?brand=vallejo&q=Bloody", Ct);
        Assert.DoesNotContain(list!.Items, paint => paint.Id == id);

        var favorites = await favorite.GetFromJsonAsync<PaginatedPaints>("/api/v1/users/me/favorite-paints", Ct);
        Assert.DoesNotContain(favorites!.Items, paint => paint.Id == id);
    }

    [Fact]
    public async Task Deleting_again_is_not_found()
    {
        var id = Vallejo("Once Only", "70.952", "8429551709521");
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"/api/v1/admin/paints/{id}", Ct)).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await _client.DeleteAsync($"/api/v1/admin/paints/{id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.DeleteAsync("/api/v1/admin/paints/999999", Ct)).StatusCode);
    }

    [Fact]
    public async Task A_bulk_delete_says_which_were_deleted_and_which_were_not()
    {
        var first = Vallejo("Bulk One", "70.961", "8429551709613");
        var second = Vallejo("Bulk Two", "70.962", "8429551709620");
        var gone = Vallejo("Bulk Gone", "70.963", "8429551709637");
        await _client.DeleteAsync($"/api/v1/admin/paints/{gone}", Ct);

        using var response = await _client.PostAsJsonAsync("/api/v1/admin/paints/delete", new { ids = new[] { first, second, gone, 999999 } }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<PaintsDeletedBody>(Ct);
        Assert.Equal(new[] { first, second }.Order(), result!.Deleted.Order());
        Assert.Equal(new[] { gone, 999999 }.Order(), result.NotDeleted.Order());
        Assert.True(IsDeletedInDb(first) && IsDeletedInDb(second));
    }

    [Fact]
    public async Task A_bulk_delete_with_no_ids_is_refused()
    {
        using var response = await _client.PostAsJsonAsync("/api/v1/admin/paints/delete", new { ids = Array.Empty<int>() }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_deleted_paint_keeps_its_barcode_taken()
    {
        var id = Vallejo("Taken Barcode", "70.971", "8429551709712");
        await _client.DeleteAsync($"/api/v1/admin/paints/{id}", Ct);

        Assert.Equal(1, Count("PaintPackages WHERE PaintId = " + id));
    }

    private sealed record PaintsDeletedBody(IReadOnlyList<int> Deleted, IReadOnlyList<int> NotDeleted);
}

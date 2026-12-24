using System.Net;
using System.Net.Http.Json;
using Colorly.Api.Common.Contracts;
using Colorly.Api.Features.Projects;
using Colorly.Api.IntegrationTests.Database;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Colorly.Api.IntegrationTests.Api;

public sealed class ProjectsTests(DatabaseFixture database) : DatabaseTest(database)
{
    private const string Route = "/api/v1/projects";

    private readonly DatabaseFixture _database = database;
    private WebApplicationFactory<Program> _api = null!;
    private HttpClient _alice = null!;
    private HttpClient _bob = null!;
    private int _red, _blue;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _api = ApiFactory.Create(_database.AppConnectionString, "Production");
        _alice = _api.CreateClient().SignInAs("alice");
        _bob = _api.CreateClient().SignInAs("bob");
        _red = UpsertPaint(BrandId("citadel"), "Red", (200, 20, 20));
        _blue = UpsertPaint(BrandId("vallejo"), "Blue", (20, 30, 200));
    }

    public override async ValueTask DisposeAsync()
    {
        _alice.Dispose();
        _bob.Dispose();
        await _api.DisposeAsync();
        await base.DisposeAsync();
    }

    private static object Body(string name, params object[] steps) => new { name, notes = "  Third company  ", steps };

    private async Task<ProjectDto> CreateAsync(HttpClient client, object body)
    {
        using var response = await client.PostAsJsonAsync(Route, body, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ProjectDto>(Ct))!;
    }

    private async Task<int> CreateRecipeAsync(HttpClient client)
    {
        using var response = await client.PostAsJsonAsync("/api/v1/recipes",
            new { name = "Mix", ingredients = new[] { new { paintId = _red, ratio = 1m, order = 1 } } }, Ct);
        return (await response.Content.ReadFromJsonAsync<RecipeDto>(Ct))!.Id;
    }

    private async Task<HttpStatusCode> SendAsync(HttpClient client, HttpMethod method, string path, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await client.SendAsync(request, Ct);
        return response.StatusCode;
    }

    [Fact]
    public async Task A_project_is_created_and_read_back_with_its_steps_in_order()
    {
        var recipe = await CreateRecipeAsync(_alice);
        await _alice.PutAsync($"/api/v1/users/me/inventory/{_red}", null, Ct);

        var created = await CreateAsync(_alice, Body(" Marines ",
            new { stage = "Primer" }, new { stage = "Basecoat", paintIds = new[] { _red, _blue }, note = "Two thin coats", isDone = true }, new { stage = "Layer", recipeId = recipe }));
        var read = (await _alice.GetFromJsonAsync<ProjectDto>($"{Route}/{created.Id}", Ct))!;

        Assert.Equal(("Marines", "Third company"), (read.Name, read.Notes));
        Assert.Equal(DateTimeKind.Utc, read.CreatedAt.Kind);
        Assert.Equal(["Primer", "Basecoat", "Layer"], read.Steps.Select(step => step.Stage));
        Assert.True(read.Steps[1].IsDone);
        Assert.Equal([(_red, "Red", "Citadel", "#C81414", true), (_blue, "Blue", "Vallejo", "#141EC8", false)],
            read.Steps[1].Paints.Select(paint => (paint.PaintId, paint.Name, paint.Brand, paint.HexCode, paint.InExistences)));
        Assert.All([read.Steps[0], read.Steps[2]], step => Assert.Empty(step.Paints));
        Assert.Equal((recipe, "Mix"), (read.Steps[2].RecipeId, read.Steps[2].RecipeName));
    }

    [Fact]
    public async Task Saving_replaces_the_steps_and_the_list_shows_the_progress()
    {
        var project = await CreateAsync(_alice, Body("Marines", new { stage = "Basecoat", paintIds = new[] { _red } }));
        await CreateAsync(_alice, Body("Empty"));

        Assert.Equal(HttpStatusCode.OK, await SendAsync(_alice, HttpMethod.Put, $"{Route}/{project.Id}",
            Body("Marines II", new { stage = "Basecoat", paintIds = new[] { _blue, _red }, isDone = true }, new { stage = "Layer", paintIds = new[] { _red } })));

        var list = (await _alice.GetFromJsonAsync<PaginatedProjects>(Route, Ct))!;
        Assert.Equal(2, list.Total);
        Assert.Equal(["Empty", "Marines II"], list.Items.Select(item => item.Name));
        Assert.Equal((2, 1), (list.Items[1].StepCount, list.Items[1].DoneCount));
        Assert.Equal(["#141EC8", "#C81414", "#C81414"], list.Items[1].Swatches);
        Assert.Empty(list.Items[0].Swatches);
    }

    [Fact]
    public async Task Someone_elses_project_is_not_found_to_read_change_or_delete()
    {
        var project = await CreateAsync(_alice, Body("Marines"));
        var path = $"{Route}/{project.Id}";

        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(_bob, HttpMethod.Get, path));
        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(_bob, HttpMethod.Put, path, Body("Stolen")));
        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(_bob, HttpMethod.Delete, path));
        Assert.Equal("Marines", (await _alice.GetFromJsonAsync<ProjectDto>(path, Ct))!.Name);

        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(_alice, HttpMethod.Delete, path));
        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(_alice, HttpMethod.Get, path));
    }

    [Fact]
    public async Task A_step_cannot_use_an_unknown_paint_or_someone_elses_recipe()
    {
        var bobs = await CreateRecipeAsync(_bob);

        Assert.Equal(HttpStatusCode.BadRequest, await SendAsync(_alice, HttpMethod.Post, Route, Body("X", new { stage = "Layer", paintIds = new[] { _red, 999999 } })));
        Assert.Equal(HttpStatusCode.BadRequest, await SendAsync(_alice, HttpMethod.Post, Route, Body("X", new { stage = "Layer", recipeId = bobs })));
        Assert.Equal(HttpStatusCode.BadRequest, await SendAsync(_alice, HttpMethod.Post, Route, Body("X", new { stage = "Glue" })));
        Assert.Equal(0, Count("Projects"));
    }

    [Fact]
    public async Task A_deleted_recipe_leaves_its_step_without_a_name()
    {
        var recipe = await CreateRecipeAsync(_alice);
        var project = await CreateAsync(_alice, Body("Marines", new { stage = "Layer", recipeId = recipe }));

        await _alice.DeleteAsync($"/api/v1/recipes/{recipe}", Ct);

        var step = Assert.Single((await _alice.GetFromJsonAsync<ProjectDto>($"{Route}/{project.Id}", Ct))!.Steps);
        Assert.Equal((recipe, null), (step.RecipeId, step.RecipeName));
    }
}

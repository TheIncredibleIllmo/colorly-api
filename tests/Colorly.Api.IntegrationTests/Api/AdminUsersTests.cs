using System.Net;
using System.Net.Http.Json;
using Colorly.Api.Common.Contracts;
using Colorly.Api.Features.Admin;
using Colorly.Api.IntegrationTests.Database;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Colorly.Api.IntegrationTests.Api;

public sealed class AdminUsersTests(DatabaseFixture database) : DatabaseTest(database)
{
    private const string Route = "/api/v1/admin/users";

    private readonly DatabaseFixture _database = database;
    private readonly FakeAvatarStore _avatars = new();
    private readonly FakeIdentityAdmin _identity = new();
    private WebApplicationFactory<Program> _api = null!;
    private HttpClient _admin = null!;
    private HttpClient _alice = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _api = ApiFactory.Create(_database.AppConnectionString, "Production", configureServices: services => services.Use(_avatars, _identity));
        _admin = _api.CreateClient().SignInAsAdmin();
        _alice = _api.CreateClient().SignInAs("alice");
        AddUser(TestSignIn.AdminId, "admin@example.com", "Admin");
        AddUser("alice", "alice@example.com", "Alice");
        AddUser("bob", "bob@example.com", "Bob");
        _identity.Admins.Add(TestSignIn.AdminId);
    }

    public override async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        _alice.Dispose();
        await _api.DisposeAsync();
        await base.DisposeAsync();
    }

    private async Task<IReadOnlyList<UserDto>> SearchAsync(string query = "") =>
        (await _admin.GetFromJsonAsync<List<UserDto>>($"{Route}{query}", Ct))!;

    [Fact]
    public async Task Search_finds_users_by_part_of_the_name_or_the_email()
    {
        Assert.Equal(["Alice"], (await SearchAsync("?q=lic")).Select(u => u.Username));
        Assert.Equal(["Bob"], (await SearchAsync("?q=bob@example")).Select(u => u.Username));
        Assert.Empty(await SearchAsync("?q=zzz"));
    }

    [Fact]
    public async Task Search_with_no_text_lists_everyone_and_pages()
    {
        Assert.Equal(3, (await SearchAsync()).Count); // alice, bob and the Admin
        Assert.Single(await SearchAsync("?take=1"));
        Assert.Equal(2, (await SearchAsync("?skip=1")).Count);
    }

    [Fact]
    public async Task Count_says_how_many_users_a_search_finds_so_the_list_can_show_the_pages()
    {
        async Task<int> CountAsync(string query = "") => (await _admin.GetFromJsonAsync<UserCountDto>($"{Route}/count{query}", Ct))!.Total;

        Assert.Equal(3, await CountAsync()); // alice, bob and the Admin: more than one page of the search with take=1
        Assert.Equal(1, await CountAsync("?q=lic"));
        Assert.Equal(1, await CountAsync("?q=bob@example"));
        Assert.Equal(0, await CountAsync("?q=zzz"));
    }

    [Fact]
    public async Task Count_refuses_a_search_text_over_100_characters()
    {
        using var response = await _admin.GetAsync($"{Route}/count?q={new string('a', 101)}", Ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Search_shows_each_users_role_and_photo_addresses_and_whether_they_are_suspended()
    {
        _identity.Admins.Add("bob");
        Execute("sp_UpdateUserAvatar", new { UserId = "alice", AvatarPath = "avatars/alice/abc" });
        Execute("sp_SuspendUser", new { UserId = "alice", SuspendedBy = TestSignIn.AdminId });
        Execute("sp_UpdateUserAvatar", new { UserId = "bob", AvatarPath = "avatars/bob/def" });

        var users = (await SearchAsync()).ToDictionary(u => u.Id);

        Assert.Equal("Admin", users["bob"].Role);
        Assert.Equal("Painter", users["alice"].Role);
        Assert.True(users["alice"].IsDeleted);
        Assert.Equal("https://photos.test/avatars/bob/def-md.webp", users["bob"].AvatarUrlMedium);
        Assert.Equal("alice@example.com", users["alice"].Email);
    }

    [Fact]
    public async Task Search_leaves_the_role_out_when_Graph_is_not_configured_or_down()
    {
        _identity.IsConfigured = false;
        Assert.All(await SearchAsync(), user => Assert.Null(user.Role));

        _identity.IsConfigured = true;
        _identity.Fail = true;
        var users = await SearchAsync();
        Assert.NotEmpty(users);
        Assert.All(users, user => Assert.Null(user.Role));
    }

    [Theory]
    [InlineData("?take=0")]
    [InlineData("?take=101")]
    [InlineData("?skip=-1")]
    public async Task Search_refuses_bad_paging(string query)
    {
        using var response = await _admin.GetAsync($"{Route}{query}", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task The_Admin_routes_are_for_Admins_only()
    {
        using var anonymous = _api.CreateClient();
        foreach (var (client, expected) in new[] { (anonymous, HttpStatusCode.Unauthorized), (_alice, HttpStatusCode.Forbidden) })
        {
            using var search = await client.GetAsync(Route, Ct);
            using var role = await client.PatchAsJsonAsync($"{Route}/bob/role", new { role = "Admin" }, Ct);
            using var suspend = await client.DeleteAsync($"{Route}/bob", Ct);
            using var count = await client.GetAsync($"{Route}/count", Ct);

            Assert.Equal([expected, expected, expected, expected], [search.StatusCode, role.StatusCode, suspend.StatusCode, count.StatusCode]);
        }
    }

    [Fact]
    public async Task A_suspended_user_is_blocked_and_nothing_of_theirs_is_deleted()
    {
        using var response = await _admin.DeleteAsync($"{Route}/alice", Ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        using var blocked = await _alice.GetAsync("/api/v1/users/me/favorite-paints", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.Equal("Alice", Admin.ExecuteScalar<string>("SELECT Username FROM Users WHERE Id = 'alice'"));
        Assert.Equal(TestSignIn.AdminId, Admin.ExecuteScalar<string>("SELECT UpdatedBy FROM Users WHERE Id = 'alice'"));
    }

    [Fact]
    public async Task Suspending_twice_is_fine_and_a_missing_user_is_not_found()
    {
        using var first = await _admin.DeleteAsync($"{Route}/alice", Ct);
        using var second = await _admin.DeleteAsync($"{Route}/alice", Ct);
        using var missing = await _admin.DeleteAsync($"{Route}/nobody", Ct);

        Assert.Equal([HttpStatusCode.NoContent, HttpStatusCode.NoContent, HttpStatusCode.NotFound], [first.StatusCode, second.StatusCode, missing.StatusCode]);
    }

    [Fact]
    public async Task An_Admin_cannot_suspend_themselves()
    {
        using var response = await _admin.DeleteAsync($"{Route}/{TestSignIn.AdminId}", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(Admin.ExecuteScalar<bool>($"SELECT IsDeleted FROM Users WHERE Id = '{TestSignIn.AdminId}'"));
    }

    [Fact]
    public async Task A_restored_user_is_let_back_in_with_their_data()
    {
        using var suspend = await _admin.DeleteAsync($"{Route}/alice", Ct);
        using var restore = await _admin.PostAsync($"{Route}/alice/restore", null, Ct);

        Assert.Equal(HttpStatusCode.NoContent, restore.StatusCode);
        using var allowed = await _alice.GetAsync("/api/v1/users/me/favorite-paints", Ct);
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        Assert.Equal(TestSignIn.AdminId, Admin.ExecuteScalar<string>("SELECT UpdatedBy FROM Users WHERE Id = 'alice'"));
        var alice = (await SearchAsync("?q=alice")).Single();
        Assert.False(alice.IsDeleted);
    }

    [Fact]
    public async Task Restoring_a_user_who_is_not_suspended_is_fine_and_a_missing_user_is_not_found()
    {
        using var active = await _admin.PostAsync($"{Route}/bob/restore", null, Ct);
        using var missing = await _admin.PostAsync($"{Route}/nobody/restore", null, Ct);

        Assert.Equal([HttpStatusCode.NoContent, HttpStatusCode.NotFound], [active.StatusCode, missing.StatusCode]);
    }

    [Fact]
    public async Task An_erased_account_cannot_be_restored()
    {
        Execute("sp_EraseUser", new { UserId = "bob" });

        using var restore = await _admin.PostAsync($"{Route}/bob/restore", null, Ct);

        Assert.Equal(HttpStatusCode.Conflict, restore.StatusCode);
        Assert.True(Admin.ExecuteScalar<bool>("SELECT IsDeleted FROM Users WHERE Id = 'bob'"));
        var bob = (await SearchAsync("?q=bob")).Single();
        Assert.True(bob is { IsDeleted: true, IsErased: true });
    }

    [Fact]
    public async Task Restoring_is_for_Admins_only()
    {
        using var anonymous = _api.CreateClient();
        using var asAnonymous = await anonymous.PostAsync($"{Route}/bob/restore", null, Ct);
        using var asPainter = await _alice.PostAsync($"{Route}/bob/restore", null, Ct);

        Assert.Equal([HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden], [asAnonymous.StatusCode, asPainter.StatusCode]);
    }

    [Fact]
    public async Task The_Admin_role_is_given_and_taken_away_through_Graph()
    {
        using var give = await _admin.PatchAsJsonAsync($"{Route}/bob/role", new { role = "Admin" }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, give.StatusCode);
        Assert.Contains("bob", _identity.Admins);

        using var take = await _admin.PatchAsJsonAsync($"{Route}/bob/role", new { role = "painter" }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, take.StatusCode);
        Assert.DoesNotContain("bob", _identity.Admins);
    }

    [Fact]
    public async Task A_role_that_does_not_exist_is_refused()
    {
        using var response = await _admin.PatchAsJsonAsync($"{Route}/bob/role", new { role = "Owner" }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.DoesNotContain("bob", _identity.Admins);
    }

    [Fact]
    public async Task An_Admin_cannot_take_the_role_from_themselves()
    {
        using var response = await _admin.PatchAsJsonAsync($"{Route}/{TestSignIn.AdminId}/role", new { role = "Painter" }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(TestSignIn.AdminId, _identity.Admins);
    }

    [Fact]
    public async Task The_role_of_a_user_who_does_not_exist_is_not_found()
    {
        using var response = await _admin.PatchAsJsonAsync($"{Route}/nobody/role", new { role = "Admin" }, Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task A_role_change_says_unavailable_when_Graph_is_not_set_up_or_down()
    {
        _identity.IsConfigured = false;
        using var notConfigured = await _admin.PatchAsJsonAsync($"{Route}/bob/role", new { role = "Admin" }, Ct);

        _identity.IsConfigured = true;
        _identity.Fail = true;
        using var down = await _admin.PatchAsJsonAsync($"{Route}/bob/role", new { role = "Admin" }, Ct);

        Assert.Equal([HttpStatusCode.ServiceUnavailable, HttpStatusCode.ServiceUnavailable], [notConfigured.StatusCode, down.StatusCode]);
    }
}

using System.Net;
using System.Text;
using Azure.Core;
using Colorlyb.Api.Common.Identity;

namespace Colorlyb.Api.Tests.Common;

public class GraphIdentityAdminTests
{
    private const string Sp = "11111111-1111-1111-1111-111111111111";
    private const string AdminRole = "22222222-2222-2222-2222-222222222222";

    private sealed class FakeCredential : TokenCredential
    {
        public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken) => new("token", DateTimeOffset.MaxValue);

        public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken) => new(GetToken(requestContext, cancellationToken));
    }

    private sealed class FakeGraph(Func<HttpRequestMessage, (HttpStatusCode, string)> answer) : HttpMessageHandler
    {
        public List<string> Calls { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls.Add($"{request.Method} {request.RequestUri!.PathAndQuery}");
            Assert.Equal("Bearer token", request.Headers.Authorization!.ToString());
            var (status, body) = answer(request);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private static (GraphIdentityAdmin Admin, FakeGraph Graph) Create(Func<HttpRequestMessage, (HttpStatusCode, string)> answer)
    {
        var graph = new FakeGraph(answer);
        var options = new GraphOptions { TenantId = "t", ClientId = "c", ClientSecret = "s", ApiServicePrincipalId = Sp, AdminAppRoleId = AdminRole };
        var http = new HttpClient(graph) { BaseAddress = new Uri(GraphIdentityAdmin.BaseAddress) };
        return (new GraphIdentityAdmin(http, options, new FakeCredential()), graph);
    }

    [Fact]
    public async Task The_admins_are_everyone_with_the_Admin_role_across_all_pages()
    {
        var (admin, graph) = Create(request => request.RequestUri!.Query.Contains("skiptoken")
            ? (HttpStatusCode.OK, $$"""{"value":[{"principalId":"carol","appRoleId":"{{AdminRole}}"}]}""")
            : (HttpStatusCode.OK, $$"""
                {"value":[{"principalId":"alice","appRoleId":"{{AdminRole}}"},{"principalId":"bob","appRoleId":"another-role"}],
                 "@odata.nextLink":"https://graph.microsoft.com/v1.0/servicePrincipals/{{Sp}}/appRoleAssignedTo?$skiptoken=x"}
                """));

        var ids = await admin.GetAdminIdsAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["alice", "carol"], ids.Order());
        Assert.Equal(2, graph.Calls.Count);
    }

    [Fact]
    public async Task Making_an_Admin_assigns_the_role_to_the_user()
    {
        var (admin, graph) = Create(_ => (HttpStatusCode.Created, "{}"));

        await admin.SetAdminAsync("alice", true, TestContext.Current.CancellationToken);

        Assert.Equal(["POST /v1.0/users/alice/appRoleAssignments"], graph.Calls);
    }

    [Fact]
    public async Task Making_an_Admin_who_is_one_already_is_fine()
    {
        var (admin, _) = Create(_ => (HttpStatusCode.BadRequest, """{"error":{"message":"Permission being assigned already exists on the object"}}"""));

        await admin.SetAdminAsync("alice", true, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Taking_the_role_away_deletes_only_the_Admin_assignment_on_this_API()
    {
        var (admin, graph) = Create(request => request.Method == HttpMethod.Get
            ? (HttpStatusCode.OK, $$"""
                {"value":[
                  {"id":"a1","appRoleId":"{{AdminRole}}","resourceId":"{{Sp}}"},
                  {"id":"a2","appRoleId":"{{AdminRole}}","resourceId":"another-app"},
                  {"id":"a3","appRoleId":"another-role","resourceId":"{{Sp}}"}]}
                """)
            : (HttpStatusCode.NoContent, ""));

        await admin.SetAdminAsync("alice", false, TestContext.Current.CancellationToken);

        Assert.Equal(["GET /v1.0/users/alice/appRoleAssignments?$select=id,appRoleId,resourceId", "DELETE /v1.0/users/alice/appRoleAssignments/a1"], graph.Calls);
    }

    [Fact]
    public async Task Deleting_a_user_who_is_already_gone_is_fine()
    {
        var (admin, graph) = Create(_ => (HttpStatusCode.NotFound, "{}"));

        await admin.DeleteUserAsync("alice", TestContext.Current.CancellationToken);

        Assert.Equal(["DELETE /v1.0/users/alice"], graph.Calls);
    }

    [Fact]
    public async Task A_refusal_from_Graph_is_reported_without_its_body()
    {
        var (admin, _) = Create(_ => (HttpStatusCode.Forbidden, "secret details"));

        var exception = await Assert.ThrowsAsync<IdentityAdminException>(() => admin.DeleteUserAsync("alice", TestContext.Current.CancellationToken));

        Assert.Contains("403", exception.Message);
        Assert.DoesNotContain("secret", exception.Message);
    }

    [Fact]
    public async Task A_network_failure_is_reported_as_an_identity_admin_failure()
    {
        var http = new HttpClient(new ThrowingHandler()) { BaseAddress = new Uri(GraphIdentityAdmin.BaseAddress) };
        var options = new GraphOptions { TenantId = "t", ClientId = "c", ClientSecret = "s", ApiServicePrincipalId = Sp, AdminAppRoleId = AdminRole };
        var admin = new GraphIdentityAdmin(http, options, new FakeCredential());

        await Assert.ThrowsAsync<IdentityAdminException>(() => admin.DeleteUserAsync("alice", TestContext.Current.CancellationToken));
    }

    private sealed class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("no network");
    }

    [Fact]
    public void Graph_is_configured_only_when_every_setting_is_there()
    {
        Assert.False(new GraphOptions().IsConfigured);
        Assert.False(new GraphOptions { TenantId = "t", ClientId = "c", ClientSecret = "s", ApiServicePrincipalId = Sp }.IsConfigured);
        Assert.True(new GraphOptions { TenantId = "t", ClientId = "c", ClientSecret = "s", ApiServicePrincipalId = Sp, AdminAppRoleId = AdminRole }.IsConfigured);
    }
}

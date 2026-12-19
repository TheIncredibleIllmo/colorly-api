using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Serialization;
using Azure.Core;
using Azure.Identity;

namespace Colorlyb.Api.Common.Identity;

public sealed class GraphOptions
{
    public const string Section = "Graph";

    /// <summary>The tenant and the app registration the API uses to call Graph (application permissions).</summary>
    public string TenantId { get; init; } = "";
    public string ClientId { get; init; } = "";
    public string ClientSecret { get; init; } = "";

    /// <summary>The object id of the API's service principal (enterprise application), the resource the Admin role belongs to.</summary>
    public string ApiServicePrincipalId { get; init; } = "";

    /// <summary>The id of the Admin app role in the API's app registration.</summary>
    public string AdminAppRoleId { get; init; } = "";

    public bool IsConfigured => new[] { TenantId, ClientId, ClientSecret, ApiServicePrincipalId, AdminAppRoleId }.All(value => value.Length > 0);
}

/// <summary>
/// Microsoft Graph over plain HTTP. Needs the application permissions User.ReadWrite.All (delete a user) and
/// AppRoleAssignment.ReadWrite.All (read and change role assignments). The secret goes in user secrets or Key Vault.
/// </summary>
public sealed class GraphIdentityAdmin(HttpClient http, GraphOptions options, TokenCredential credential) : IIdentityAdmin
{
    public const string BaseAddress = "https://graph.microsoft.com/v1.0/";
    private static readonly string[] Scopes = ["https://graph.microsoft.com/.default"];

    public bool IsConfigured => true;

    public async Task<IReadOnlySet<string>> GetAdminIdsAsync(CancellationToken ct)
    {
        var admins = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string? next = $"servicePrincipals/{options.ApiServicePrincipalId}/appRoleAssignedTo?$select=principalId,appRoleId&$top=999";

        while (next is not null)
        {
            using var response = await SendAsync(HttpMethod.Get, next, null, ct);
            var page = await response.Content.ReadFromJsonAsync<Page<Assignment>>(ct)
                ?? throw new IdentityAdminException("Graph returned an empty answer.");
            foreach (var assignment in page.Value.Where(a => AdminRole(a.AppRoleId) && a.PrincipalId is not null))
                admins.Add(assignment.PrincipalId!);
            next = page.NextLink;
        }

        return admins;
    }

    public async Task SetAdminAsync(string userId, bool admin, CancellationToken ct)
    {
        var id = Uri.EscapeDataString(userId);
        if (admin)
        {
            var body = new { principalId = userId, resourceId = options.ApiServicePrincipalId, appRoleId = options.AdminAppRoleId };
            // Graph answers 400 "Permission being assigned already exists" when the user is an Admin already.
            using var response = await SendAsync(HttpMethod.Post, $"users/{id}/appRoleAssignments", JsonContent.Create(body), ct, allow: AlreadyAssignedAsync);
            return;
        }

        using var list = await SendAsync(HttpMethod.Get, $"users/{id}/appRoleAssignments?$select=id,appRoleId,resourceId", null, ct, allow: NotFound);
        if (list.StatusCode == HttpStatusCode.NotFound)
            return;

        var assignments = (await list.Content.ReadFromJsonAsync<Page<Assignment>>(ct))?.Value ?? [];
        foreach (var assignment in assignments.Where(a => AdminRole(a.AppRoleId)
                     && string.Equals(a.ResourceId, options.ApiServicePrincipalId, StringComparison.OrdinalIgnoreCase)))
            using (await SendAsync(HttpMethod.Delete, $"users/{id}/appRoleAssignments/{Uri.EscapeDataString(assignment.Id!)}", null, ct, allow: NotFound))
            {
            }
    }

    public async Task DeleteUserAsync(string userId, CancellationToken ct)
    {
        using var response = await SendAsync(HttpMethod.Delete, $"users/{Uri.EscapeDataString(userId)}", null, ct, allow: NotFound);
    }

    private static Task<bool> NotFound(HttpResponseMessage response) => Task.FromResult(response.StatusCode == HttpStatusCode.NotFound);

    private static async Task<bool> AlreadyAssignedAsync(HttpResponseMessage response) =>
        response.StatusCode == HttpStatusCode.BadRequest
        && (await response.Content.ReadAsStringAsync()).Contains("already exists", StringComparison.OrdinalIgnoreCase);

    private bool AdminRole(string? appRoleId) => string.Equals(appRoleId, options.AdminAppRoleId, StringComparison.OrdinalIgnoreCase);

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method, string path, HttpContent? content, CancellationToken ct, Func<HttpResponseMessage, Task<bool>>? allow = null)
    {
        HttpResponseMessage? response = null;
        try
        {
            var token = await credential.GetTokenAsync(new TokenRequestContext(Scopes), ct);
            using var request = new HttpRequestMessage(method, path) { Content = content };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);

            response = await http.SendAsync(request, ct);
            if (response.IsSuccessStatusCode || (allow is not null && await allow(response)))
                return response;

            throw new IdentityAdminException($"Microsoft Graph answered {(int)response.StatusCode} to {method} {path.Split('?')[0]}.");
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or AuthenticationFailedException or CredentialUnavailableException
                                          && !ct.IsCancellationRequested)
        {
            response?.Dispose();
            throw new IdentityAdminException("Microsoft Graph could not be reached.", exception);
        }
        catch
        {
            response?.Dispose();
            throw;
        }
    }

    private sealed record Page<T>(
        [property: JsonPropertyName("value")] List<T> Value,
        [property: JsonPropertyName("@odata.nextLink")] string? NextLink);

    private sealed record Assignment(
        [property: JsonPropertyName("id")] string? Id,
        [property: JsonPropertyName("principalId")] string? PrincipalId,
        [property: JsonPropertyName("appRoleId")] string? AppRoleId,
        [property: JsonPropertyName("resourceId")] string? ResourceId);
}

public static class IdentityAdminSetup
{
    public static void AddIdentityAdmin(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection(GraphOptions.Section).Get<GraphOptions>() ?? new GraphOptions();
        if (!options.IsConfigured)
        {
            services.AddSingleton<IIdentityAdmin, UnconfiguredIdentityAdmin>();
            return;
        }

        services.AddSingleton(options);
        services.AddSingleton<TokenCredential>(new ClientSecretCredential(options.TenantId, options.ClientId, options.ClientSecret));
        services.AddHttpClient<IIdentityAdmin, GraphIdentityAdmin>(client => client.BaseAddress = new Uri(GraphIdentityAdmin.BaseAddress));
    }
}

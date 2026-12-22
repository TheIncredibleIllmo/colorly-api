using Azure;
using Azure.AI.DocumentIntelligence;
using Azure.Core;
using Azure.Identity;

namespace Colorly.Api.Common.Ocr;

/// <summary>
/// The prebuilt-read model, reached with the app's own identity: Managed Identity in Azure and the developer's
/// `az login` on a laptop. There is no key. See docs/architecture/existences.md.
/// </summary>
public sealed class DocumentIntelligenceTextReader(DocumentIntelligenceClient client) : ITextReader
{
    public const string EndpointSetting = "DocumentIntelligence:Endpoint";

    public static DocumentIntelligenceClient CreateClient(string endpoint, TokenCredential? credential = null) =>
        new(new Uri(endpoint), credential ?? new DefaultAzureCredential());

    /// <summary>
    /// True when running on Azure App Service / Container Apps where a Managed Identity endpoint is present. Even when
    /// ASPNETCORE_ENVIRONMENT is Development (as on dev App Service), Azure hosts must use Managed Identity rather than
    /// the laptop-only LocalCredential.
    /// </summary>
    public static bool IsHostedInAzure(Func<string, string?>? getEnvironmentVariable = null)
    {
        var read = getEnvironmentVariable ?? Environment.GetEnvironmentVariable;
        return !string.IsNullOrEmpty(read("IDENTITY_ENDPOINT")) || !string.IsNullOrEmpty(read("WEBSITE_SITE_NAME"));
    }

    /// <summary>
    /// For a developer's computer: `az login` and the other developer tools, without Managed Identity. On a laptop there is
    /// no Azure metadata service, and DefaultAzureCredential stops at that probe (after about three minutes of retries)
    /// before it ever tries `az login`, so every photo read failed.
    /// </summary>
    public static TokenCredential LocalCredential() => new DefaultAzureCredential(new DefaultAzureCredentialOptions
    {
        ExcludeManagedIdentityCredential = true,
        ExcludeWorkloadIdentityCredential = true,
    });

    public async Task<IReadOnlyList<string>> ReadLinesAsync(BinaryData image, CancellationToken ct)
    {
        try
        {
            var operation = await client.AnalyzeDocumentAsync(
                WaitUntil.Completed, "prebuilt-read", image, cancellationToken: ct);

            return [.. operation.Value.Pages.SelectMany(page => page.Lines).Select(line => line.Content)];
        }
        catch (Exception error) when (error is RequestFailedException or AuthenticationFailedException or CredentialUnavailableException)
        {
            throw new TextReaderUnavailableException("The text reader could not read the photo.", error);
        }
    }
}

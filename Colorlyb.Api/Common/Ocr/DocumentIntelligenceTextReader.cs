using Azure;
using Azure.AI.DocumentIntelligence;
using Azure.Core;
using Azure.Identity;

namespace Colorlyb.Api.Common.Ocr;

/// <summary>
/// The prebuilt-read model, reached with the app's own identity: Managed Identity in Azure and the developer's
/// `az login` on a laptop. There is no key. See docs/architecture/existences.md.
/// </summary>
public sealed class DocumentIntelligenceTextReader(DocumentIntelligenceClient client) : ITextReader
{
    public const string EndpointSetting = "DocumentIntelligence:Endpoint";

    public static DocumentIntelligenceClient CreateClient(string endpoint, TokenCredential? credential = null) =>
        new(new Uri(endpoint), credential ?? new DefaultAzureCredential());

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

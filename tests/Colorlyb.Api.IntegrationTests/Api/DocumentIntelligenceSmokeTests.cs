using Colorlyb.Api.Common.Ocr;

namespace Colorlyb.Api.IntegrationTests.Api;

/// <summary>
/// Reads one real photo through the real Document Intelligence resource. It is skipped unless
/// COLORLYB_DOCINT_ENDPOINT and COLORLYB_DOCINT_PHOTO are set, so CI and a fresh clone never need Azure. It signs in
/// with `az login`, so the account needs the "Cognitive Services User" role on the resource.
/// </summary>
public class DocumentIntelligenceSmokeTests
{
    [Fact]
    public async Task The_real_reader_reads_the_code_printed_on_a_label()
    {
        var endpoint = Environment.GetEnvironmentVariable("COLORLYB_DOCINT_ENDPOINT");
        var photo = Environment.GetEnvironmentVariable("COLORLYB_DOCINT_PHOTO");
        Assert.SkipUnless(endpoint is { Length: > 0 } && photo is { Length: > 0 }, "No Document Intelligence endpoint or photo set.");

        var reader = new DocumentIntelligenceTextReader(DocumentIntelligenceTextReader.CreateClient(endpoint!));

        var image = BinaryData.FromBytes(await File.ReadAllBytesAsync(photo!, TestContext.Current.CancellationToken));
        var first = System.Diagnostics.Stopwatch.StartNew();
        var lines = await reader.ReadLinesAsync(image, TestContext.Current.CancellationToken);
        var firstMs = first.ElapsedMilliseconds;
        var second = System.Diagnostics.Stopwatch.StartNew();
        await reader.ReadLinesAsync(image, TestContext.Current.CancellationToken);
        TestContext.Current.SendDiagnosticMessage($"first read {firstMs} ms (includes sign-in), second read {second.ElapsedMilliseconds} ms");

        Assert.Contains(lines, line => line.Contains("70.951"));
        Assert.Contains(Colorlyb.Core.BrandCodes.Candidates(lines), token => token == "70951");
    }
}

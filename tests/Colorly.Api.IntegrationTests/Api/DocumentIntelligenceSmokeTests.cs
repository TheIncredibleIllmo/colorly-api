using Colorly.Api.Common.Ocr;

namespace Colorly.Api.IntegrationTests.Api;

/// <summary>
/// Reads one real photo through the real Document Intelligence resource. It is skipped unless
/// COLORLY_DOCINT_ENDPOINT and COLORLY_DOCINT_PHOTO are set, so CI and a fresh clone never need Azure. COLORLY_DOCINT_CODE
/// is the code printed on that pot (default 70.951). It signs in with `az login`, so the account needs the
/// "Cognitive Services User" role on the resource. The assertion message lists every line the reader returned.
/// </summary>
public class DocumentIntelligenceSmokeTests
{
    [Fact]
    public async Task The_real_reader_reads_the_code_printed_on_a_label()
    {
        var endpoint = Environment.GetEnvironmentVariable("COLORLY_DOCINT_ENDPOINT");
        var photo = Environment.GetEnvironmentVariable("COLORLY_DOCINT_PHOTO");
        Assert.SkipUnless(endpoint is { Length: > 0 } && photo is { Length: > 0 }, "No Document Intelligence endpoint or photo set.");

        var reader = new DocumentIntelligenceTextReader(DocumentIntelligenceTextReader.CreateClient(endpoint!, DocumentIntelligenceTextReader.LocalCredential()));

        var image = BinaryData.FromBytes(await File.ReadAllBytesAsync(photo!, TestContext.Current.CancellationToken));
        var first = System.Diagnostics.Stopwatch.StartNew();
        var lines = await reader.ReadLinesAsync(image, TestContext.Current.CancellationToken);
        var firstMs = first.ElapsedMilliseconds;
        var second = System.Diagnostics.Stopwatch.StartNew();
        await reader.ReadLinesAsync(image, TestContext.Current.CancellationToken);
        TestContext.Current.SendDiagnosticMessage($"first read {firstMs} ms (includes sign-in), second read {second.ElapsedMilliseconds} ms");

        var code = Environment.GetEnvironmentVariable("COLORLY_DOCINT_CODE") is { Length: > 0 } given ? given : "70.951";
        var seen = "Lines read: " + string.Join(" | ", lines);
        Assert.True(lines.Any(line => line.Contains(code)), seen);
        Assert.True(Colorly.Core.BrandCodes.Candidates(lines).Contains(Colorly.Core.BrandCodes.Normalize(code)!), seen);
    }
}

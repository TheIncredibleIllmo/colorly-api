namespace Colorlyb.Api.Common.Ocr;

/// <summary>Reads the printed text in a photo. The one implementation calls Azure AI Document Intelligence.</summary>
public interface ITextReader
{
    /// <returns>The lines of text found, top to bottom; empty when the photo has none.</returns>
    Task<IReadOnlyList<string>> ReadLinesAsync(BinaryData image, CancellationToken ct);
}

/// <summary>
/// Stands in when no Document Intelligence endpoint is configured: "Read code" is off, not faked, and barcode and
/// manual entry still work. See docs/local-setup/local-development-platforms.md.
/// </summary>
public sealed class UnconfiguredTextReader : ITextReader
{
    public Task<IReadOnlyList<string>> ReadLinesAsync(BinaryData image, CancellationToken ct) =>
        throw new TextReaderUnavailableException("No Document Intelligence endpoint is configured.", new InvalidOperationException());
}

/// <summary>The reader could not be reached or refused the photo (a billing, access or service problem).</summary>
public sealed class TextReaderUnavailableException(string message, Exception inner) : Exception(message, inner);

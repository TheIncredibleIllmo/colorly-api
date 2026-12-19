namespace Colorlyb.Api.IntegrationTests.Api;

/// <summary>Photo headers with a size and nothing else. The checks read only the header; the text reader is a fake.</summary>
internal static class TestImages
{
    public static byte[] Png(int width, int height, int padTo = 0)
    {
        byte[] bytes =
        [
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
            0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R',
            (byte)(width >> 24), (byte)(width >> 16), (byte)(width >> 8), (byte)width,
            (byte)(height >> 24), (byte)(height >> 16), (byte)(height >> 8), (byte)height,
            8, 2, 0, 0, 0
        ];
        return Pad(bytes, padTo);
    }

    public static byte[] Jpeg(int width, int height, int padTo = 0)
    {
        byte[] bytes =
        [
            0xFF, 0xD8,
            0xFF, 0xE0, 0, 16, (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0, 1, 1, 0, 0, 1, 0, 1, 0, 0,
            0xFF, 0xC0, 0, 17, 8, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, 3, 1, 0x22, 0, 2, 0x11, 1, 3, 0x11, 1
        ];
        return Pad(bytes, padTo);
    }

    private static byte[] Pad(byte[] bytes, int length) =>
        length <= bytes.Length ? bytes : [.. bytes, .. new byte[length - bytes.Length]];
}

/// <summary>Returns the lines it was given, and counts the photos it was asked to read.</summary>
internal sealed class FakeTextReader(params string[] lines) : Colorlyb.Api.Common.Ocr.ITextReader
{
    public int Calls { get; private set; }
    public bool Fails { get; init; }

    public Task<IReadOnlyList<string>> ReadLinesAsync(BinaryData image, CancellationToken ct)
    {
        Calls++;
        return Fails
            ? throw new Colorlyb.Api.Common.Ocr.TextReaderUnavailableException("down", new InvalidOperationException())
            : Task.FromResult<IReadOnlyList<string>>(lines);
    }
}

namespace Colorlyb.Core;

/// <summary>What the first bytes of a photo say about it, so a bad upload is refused before it is sent anywhere.</summary>
public readonly record struct ImageInfo(string Format, int Width, int Height)
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <returns>The format and size of a JPEG or PNG, or null for anything else or a damaged header.</returns>
    public static ImageInfo? Read(ReadOnlySpan<byte> data) =>
        data.StartsWith(PngSignature) ? ReadPng(data)
        : data.Length > 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF ? ReadJpeg(data)
        : null;

    private static ImageInfo? ReadPng(ReadOnlySpan<byte> data)
    {
        // Signature (8), then the IHDR chunk: length (4), "IHDR" (4), width (4), height (4).
        if (data.Length < 24 || !data.Slice(12, 4).SequenceEqual("IHDR"u8))
            return null;

        var width = (int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(data[16..]);
        var height = (int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(data[20..]);
        return new("png", width, height);
    }

    private static ImageInfo? ReadJpeg(ReadOnlySpan<byte> data)
    {
        var i = 2;
        while (i + 4 <= data.Length)
        {
            if (data[i] != 0xFF)
                return null;

            var marker = data[i + 1];
            if (marker == 0xFF) { i++; continue; }                 // padding
            if (marker is 0x01 or (>= 0xD0 and <= 0xD7)) { i += 2; continue; } // markers without a length

            var length = (data[i + 2] << 8) | data[i + 3];
            // Start-of-frame markers (not DHT 0xC4, JPG 0xC8 or DAC 0xCC) carry the size.
            if (marker is >= 0xC0 and <= 0xCF && marker is not (0xC4 or 0xC8 or 0xCC))
            {
                if (i + 9 > data.Length)
                    return null;
                return new("jpeg", (data[i + 7] << 8) | data[i + 8], (data[i + 5] << 8) | data[i + 6]);
            }

            i += 2 + length;
        }
        return null;
    }
}

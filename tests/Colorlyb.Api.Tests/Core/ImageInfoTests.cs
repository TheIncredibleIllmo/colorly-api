using Colorlyb.Core;

namespace Colorlyb.Api.Tests.Core;

public class ImageInfoTests
{
    private static byte[] Png(int width, int height)
    {
        var data = new byte[33];
        byte[] signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        signature.CopyTo(data, 0);
        data[11] = 13; // IHDR length
        "IHDR"u8.CopyTo(data.AsSpan(12));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(16), (uint)width);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(20), (uint)height);
        return data;
    }

    // SOI, an APP0 segment, then a baseline start-of-frame (SOF0) with the size.
    private static byte[] Jpeg(int width, int height, byte sofMarker = 0xC0) =>
    [
        0xFF, 0xD8,
        0xFF, 0xE0, 0x00, 0x04, 0x00, 0x00,
        0xFF, sofMarker, 0x00, 0x0B, 0x08, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, 0x01, 0x01
    ];

    [Fact]
    public void Read_gives_the_size_of_a_PNG() =>
        Assert.Equal(new ImageInfo("png", 640, 480), ImageInfo.Read(Png(640, 480)));

    [Fact]
    public void Read_gives_the_size_of_a_JPEG() =>
        Assert.Equal(new ImageInfo("jpeg", 1024, 768), ImageInfo.Read(Jpeg(1024, 768)));

    [Fact]
    public void Read_finds_the_size_in_a_progressive_JPEG() =>
        Assert.Equal(new ImageInfo("jpeg", 300, 200), ImageInfo.Read(Jpeg(300, 200, 0xC2)));

    [Fact]
    public void Read_returns_null_for_a_PNG_without_the_IHDR_chunk()
    {
        var data = Png(10, 10);
        data[12] = (byte)'X';

        Assert.Null(ImageInfo.Read(data));
    }

    [Fact]
    public void Read_returns_null_for_a_truncated_PNG() =>
        Assert.Null(ImageInfo.Read(Png(10, 10).AsSpan(0, 20)));

    [Fact]
    public void Read_returns_null_for_a_JPEG_with_no_start_of_frame() =>
        Assert.Null(ImageInfo.Read([0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x04, 0x00, 0x00]));

    [Theory]
    [InlineData(new byte[] { })]
    [InlineData(new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61 })] // a GIF
    [InlineData(new byte[] { 0x25, 0x50, 0x44, 0x46 })]             // a PDF
    public void Read_returns_null_for_any_other_format(byte[] data) =>
        Assert.Null(ImageInfo.Read(data));
}

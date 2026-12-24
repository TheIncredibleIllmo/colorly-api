using System.Text;
using Colorly.Api.Common.ProjectPhotos;
using SkiaSharp;

namespace Colorly.Api.Tests.Common;

public class ProjectPhotoImagesTests
{
    private static (int Width, int Height) SizeOf(byte[] data)
    {
        using var codec = SKCodec.Create(new SKMemoryStream(data))!;
        return (codec.Info.Width, codec.Info.Height);
    }

    [Theory]
    [InlineData(3200, 1600, 1600, 800, 480, 240)] // shrunk, whole: nothing is cut off
    [InlineData(1000, 2000, 800, 1600, 240, 480)]
    [InlineData(300, 200, 300, 200, 300, 200)]    // never enlarged
    public void The_two_sizes_keep_the_shape_of_the_photo(int width, int height, int largeWidth, int largeHeight, int smallWidth, int smallHeight)
    {
        var photo = ProjectPhotoImages.Process(AvatarImagesTests.Image(width, height, SKEncodedImageFormat.Jpeg)).Value!;

        Assert.Equal((largeWidth, largeHeight), (photo.Width, photo.Height));
        Assert.Equal((largeWidth, largeHeight), SizeOf(photo.Large));
        Assert.Equal((smallWidth, smallHeight), SizeOf(photo.Small));
    }

    [Fact]
    public void A_phones_photo_is_turned_upright_and_loses_what_the_phone_wrote_in_it()
    {
        // JPEG, then an EXIF block with "turn it a quarter to the right" and a text that stands for the place.
        var jpeg = AvatarImagesTests.Image(400, 200, SKEncodedImageFormat.Jpeg);
        byte[] exif =
        [
            .. "Exif\0\0MM\0*"u8, 0, 0, 0, 8, 0, 1,
            0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, 6, 0, 0,
            0, 0, 0, 0, .. "SecretPlace"u8
        ];
        byte[] tagged = [.. jpeg[..2], 0xFF, 0xE1, 0, (byte)(exif.Length + 2), .. exif, .. jpeg[2..]];

        var photo = ProjectPhotoImages.Process(tagged).Value!;

        Assert.Equal((200, 400), (photo.Width, photo.Height));
        foreach (var stored in new[] { photo.Small, photo.Large })
            Assert.DoesNotContain("SecretPlace", Encoding.Latin1.GetString(stored));
    }

    [Theory]
    [InlineData(63, 200)]
    [InlineData(200, 63)]
    public void A_tiny_photo_is_refused(int width, int height) =>
        Assert.Contains("64", ProjectPhotoImages.Process(AvatarImagesTests.Image(width, height)).Error!.Value.Message);

    [Fact]
    public void A_picture_too_big_to_hold_in_memory_is_refused_before_it_is_opened()
    {
        // A PNG that says it is 20,000 x 20,000 pixels, and nothing else: 1.6 GB if it were opened.
        byte[] png =
        [
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
            0, 0, 0, 13, .. "IHDR"u8, 0, 0, 0x4E, 0x20, 0, 0, 0x4E, 0x20, 8, 2, 0, 0, 0, 0x6C, 0x12, 0xD1, 0x6E,
            0, 0, 0, 0, .. "IDAT"u8, 0x35, 0xAF, 0x06, 0x1E
        ];

        Assert.Contains("25", ProjectPhotoImages.Process(png).Error!.Value.Message);
    }

    [Fact]
    public void Bytes_that_only_look_like_an_image_are_refused() =>
        Assert.False(ProjectPhotoImages.Process([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. new byte[2000]]).IsSuccess);
}

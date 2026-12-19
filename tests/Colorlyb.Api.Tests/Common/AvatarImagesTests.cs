using Colorlyb.Api.Common.Avatars;
using SkiaSharp;

namespace Colorlyb.Api.Tests.Common;

public class AvatarImagesTests
{
    /// <summary>A real image of one color with a lighter square in the middle, so a crop and a resize can be checked.</summary>
    internal static byte[] Image(int width, int height, SKEncodedImageFormat format = SKEncodedImageFormat.Png)
    {
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.DarkRed);
            using var paint = new SKPaint { Color = SKColors.White };
            canvas.DrawRect(width / 2f - 20, height / 2f - 20, 40, 40, paint);
        }
        using var image = SKImage.FromBitmap(bitmap);
        return image.Encode(format, 90).ToArray();
    }

    private static (int Width, int Height) SizeOf(byte[] data)
    {
        using var codec = SKCodec.Create(new SKMemoryStream(data))!;
        return (codec.Info.Width, codec.Info.Height);
    }

    [Theory]
    [InlineData(SKEncodedImageFormat.Png)]
    [InlineData(SKEncodedImageFormat.Jpeg)]
    [InlineData(SKEncodedImageFormat.Webp)]
    public void A_photo_in_each_allowed_format_gives_a_64_and_a_256_pixel_WebP(SKEncodedImageFormat format)
    {
        var result = AvatarImages.Process(Image(400, 400, format));

        Assert.True(result.IsSuccess);
        Assert.Equal((64, 64), SizeOf(result.Value!.Small));
        Assert.Equal((256, 256), SizeOf(result.Value.Medium));
        Assert.True(AvatarImages.IsAllowedType(result.Value.Small)); // WebP is an allowed type
    }

    [Fact]
    public void A_wide_photo_is_cut_to_a_square_from_the_middle()
    {
        var result = AvatarImages.Process(Image(800, 300));

        using var medium = SKBitmap.Decode(result.Value!.Medium);
        Assert.Equal((256, 256), (medium.Width, medium.Height));
        Assert.Equal(SKColors.White, medium.GetPixel(128, 128).WithAlpha(255)); // the middle of the photo is still the middle
        Assert.True(medium.GetPixel(2, 2).Red < 200); // the corner is the dark background
    }

    [Theory]
    [InlineData(199, 400)]
    [InlineData(400, 199)]
    [InlineData(100, 100)]
    public void A_photo_below_200_pixels_on_a_side_is_refused(int width, int height)
    {
        var result = AvatarImages.Process(Image(width, height));

        Assert.False(result.IsSuccess);
        Assert.Contains("200x200", result.Error!.Value.Message);
    }

    [Fact]
    public void The_smallest_accepted_photo_is_200_by_200() =>
        Assert.True(AvatarImages.Process(Image(200, 200)).IsSuccess);

    [Fact]
    public void Bytes_that_look_like_an_image_but_are_not_one_are_refused()
    {
        byte[] data = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. new byte[2000]];

        Assert.False(AvatarImages.Process(data).IsSuccess);
    }

    [Fact]
    public void A_file_type_is_known_by_its_first_bytes_not_by_a_name()
    {
        Assert.True(AvatarImages.IsAllowedType(Image(10, 10)));
        Assert.False(AvatarImages.IsAllowedType("GIF89a"u8));
        Assert.False(AvatarImages.IsAllowedType("<svg xmlns='http://www.w3.org/2000/svg'/>"u8));
        Assert.False(AvatarImages.IsAllowedType([]));
    }
}

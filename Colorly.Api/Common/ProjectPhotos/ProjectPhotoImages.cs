using Colorly.Api.Common.Avatars;
using Colorly.Api.Common.Results;
using SkiaSharp;

namespace Colorly.Api.Common.ProjectPhotos;

/// <summary>The two stored sizes of a project photo, both WebP, and the measures of the large one.</summary>
public sealed record ProjectPhotoVariants(byte[] Small, byte[] Large, int Width, int Height);

/// <summary>
/// Checks a project photo and makes its two sizes. The picture is drawn again, so what the phone wrote in the file (where it
/// was taken, the device) is not kept.
/// </summary>
public static class ProjectPhotoImages
{
    public const int MinBytes = 1024;
    public const int MaxBytes = 8 * 1024 * 1024;
    public const int MinSidePixels = 64;

    /// <summary>A picture takes 4 bytes a pixel in memory while it is resized. The web app sends at most 2,048 pixels a side.</summary>
    public const int MaxPixels = 25_000_000;

    /// <summary>The longest side of each size: a card, and the whole screen with room to zoom in on a color.</summary>
    public const int SmallSide = 480;
    public const int LargeSide = 1600;

    public static Result<ProjectPhotoVariants> Process(byte[] data)
    {
        using var codec = SKCodec.Create(new SKMemoryStream(data));
        if (codec is null)
            return Invalid("The photo could not be read as an image.");

        var (width, height) = (codec.Info.Width, codec.Info.Height);
        if (Math.Min(width, height) < MinSidePixels)
            return Invalid($"Each side of the photo must be at least {MinSidePixels} pixels.");
        if ((long)width * height > MaxPixels)
            return Invalid($"The photo must be at most {MaxPixels / 1_000_000} megapixels.");

        using var decoded = SKBitmap.Decode(codec);
        if (decoded is null)
            return Invalid("The photo could not be read as an image.");

        using var upright = AvatarImages.Orient(decoded, codec.EncodedOrigin);
        var large = Fit(upright, LargeSide);
        return Result<ProjectPhotoVariants>.Success(
            new(Resize(upright, Fit(upright, SmallSide), quality: 80), Resize(upright, large, quality: 88), large.Width, large.Height));
    }

    private static Result<ProjectPhotoVariants> Invalid(string message) =>
        Result<ProjectPhotoVariants>.Failure(Error.Validation("Photo", message));

    /// <summary>The size with its longest side at most <paramref name="side"/>; a smaller photo is not enlarged.</summary>
    private static SKSizeI Fit(SKBitmap bitmap, int side)
    {
        var scale = Math.Min(1.0, (double)side / Math.Max(bitmap.Width, bitmap.Height));
        return new(Math.Max(1, (int)Math.Round(bitmap.Width * scale)), Math.Max(1, (int)Math.Round(bitmap.Height * scale)));
    }

    private static byte[] Resize(SKBitmap bitmap, SKSizeI size, int quality)
    {
        // Mipmaps: a phone's photo is often shrunk to a tenth, and a plain filter would skip pixels.
        using var resized = bitmap.Resize(new SKImageInfo(size.Width, size.Height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear))
            ?? throw new InvalidOperationException("The photo could not be resized.");
        using var image = SKImage.FromBitmap(resized);
        using var encoded = image.Encode(SKEncodedImageFormat.Webp, quality);
        return encoded.ToArray();
    }
}

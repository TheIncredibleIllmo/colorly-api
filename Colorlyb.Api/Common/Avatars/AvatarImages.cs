using Colorlyb.Api.Common.Results;
using SkiaSharp;

namespace Colorlyb.Api.Common.Avatars;

/// <summary>The two stored sizes of a profile photo, both WebP.</summary>
public sealed record AvatarVariants(byte[] Small, byte[] Medium);

/// <summary>Checks a profile photo and makes its two sizes. See docs/architecture/user-avatar-storage.md.</summary>
public static class AvatarImages
{
    public const int MinBytes = 1024;
    public const int MaxBytes = 5 * 1024 * 1024;
    public const int MinSidePixels = 200;
    public const int MaxSidePixels = 10_000;
    public const int SmallSide = 64;
    public const int MediumSide = 256;

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>JPEG, PNG or WebP, by the file's own first bytes: the content type and the file name are the client's word only.</summary>
    public static bool IsAllowedType(ReadOnlySpan<byte> data) =>
        data.StartsWith(PngSignature)
        || (data.Length > 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
        || (data.Length > 12 && data[..4].SequenceEqual("RIFF"u8) && data.Slice(8, 4).SequenceEqual("WEBP"u8));

    /// <returns>The two sizes, cropped to a square from the middle, or why the photo cannot be used.</returns>
    public static Result<AvatarVariants> Process(byte[] data)
    {
        using var codec = SKCodec.Create(new SKMemoryStream(data));
        if (codec is null)
            return Invalid("The photo could not be read as an image.");

        var (width, height) = (codec.Info.Width, codec.Info.Height);
        if (Math.Min(width, height) < MinSidePixels)
            return Invalid($"The photo must be at least {MinSidePixels}x{MinSidePixels} pixels.");
        if (Math.Max(width, height) > MaxSidePixels)
            return Invalid($"The photo must be at most {MaxSidePixels} pixels on each side.");

        using var decoded = SKBitmap.Decode(codec);
        if (decoded is null)
            return Invalid("The photo could not be read as an image.");

        using var upright = Orient(decoded, codec.EncodedOrigin);
        using var square = CropToSquare(upright);
        return Result<AvatarVariants>.Success(new(Resize(square, SmallSide), Resize(square, MediumSide)));
    }

    private static Result<AvatarVariants> Invalid(string message) =>
        Result<AvatarVariants>.Failure(Error.Validation("Avatar", message));

    // Phones store the photo as the sensor saw it and note in the file how to turn it.
    private static SKBitmap Orient(SKBitmap bitmap, SKEncodedOrigin origin)
    {
        var (degrees, swap) = origin switch
        {
            SKEncodedOrigin.RightTop => (90f, true),
            SKEncodedOrigin.BottomRight => (180f, false),
            SKEncodedOrigin.LeftBottom => (270f, true),
            _ => (0f, false)
        };
        if (degrees == 0)
            return bitmap.Copy();

        var turned = new SKBitmap(swap ? bitmap.Height : bitmap.Width, swap ? bitmap.Width : bitmap.Height);
        using var canvas = new SKCanvas(turned);
        canvas.Translate(turned.Width / 2f, turned.Height / 2f);
        canvas.RotateDegrees(degrees);
        canvas.Translate(-bitmap.Width / 2f, -bitmap.Height / 2f);
        canvas.DrawBitmap(bitmap, 0, 0, new SKSamplingOptions(SKCubicResampler.Mitchell));
        return turned;
    }

    private static SKBitmap CropToSquare(SKBitmap bitmap)
    {
        var side = Math.Min(bitmap.Width, bitmap.Height);
        var area = SKRectI.Create((bitmap.Width - side) / 2, (bitmap.Height - side) / 2, side, side);
        var square = new SKBitmap();
        bitmap.ExtractSubset(square, area);
        return square;
    }

    private static byte[] Resize(SKBitmap square, int side)
    {
        using var resized = square.Resize(new SKImageInfo(side, side), new SKSamplingOptions(SKCubicResampler.Mitchell))
            ?? throw new InvalidOperationException("The photo could not be resized.");
        using var image = SKImage.FromBitmap(resized);
        using var encoded = image.Encode(SKEncodedImageFormat.Webp, 80);
        return encoded.ToArray();
    }
}

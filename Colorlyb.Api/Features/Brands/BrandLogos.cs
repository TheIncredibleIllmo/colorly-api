using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Colorlyb.Api.Common.Results;
using SkiaSharp;

namespace Colorlyb.Api.Features.Brands;

/// <summary>Where brand logos are kept. Blob Storage in the app; a fake in tests.</summary>
public interface IBrandLogoStore
{
    bool IsConfigured { get; }

    /// <summary>Saves the logo under a new name and returns its public address, which goes in Brands.LogoUrl.</summary>
    Task<string> SaveAsync(int brandId, byte[] webp, CancellationToken ct);

    /// <summary>Deletes the brand's earlier logos, keeping the one at <paramref name="keepUrl"/>.</summary>
    Task DeleteOthersAsync(int brandId, string keepUrl, CancellationToken ct);
}

/// <summary>
/// Logos in the "brand-logos" container, public to read: blobs {brandId}/{uploadId}.webp. A new upload gets a new name,
/// so a browser or CDN can keep a logo for a year.
/// </summary>
public sealed class BlobBrandLogoStore(BlobServiceClient service) : IBrandLogoStore
{
    public const string Container = "brand-logos";

    private readonly SemaphoreSlim _ready = new(1, 1);
    private bool _containerExists;

    public bool IsConfigured => true;

    public async Task<string> SaveAsync(int brandId, byte[] webp, CancellationToken ct)
    {
        var container = await EnsureContainerAsync(ct);
        var blob = container.GetBlobClient($"{brandId}/{Guid.NewGuid():N}.webp");
        var options = new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders { ContentType = "image/webp", CacheControl = "public, max-age=31536000, immutable" }
        };
        await blob.UploadAsync(new BinaryData(webp), options, ct);
        return blob.Uri.AbsoluteUri;
    }

    public async Task DeleteOthersAsync(int brandId, string keepUrl, CancellationToken ct)
    {
        var container = service.GetBlobContainerClient(Container);
        await foreach (var blob in container.GetBlobsAsync(BlobTraits.None, BlobStates.None, $"{brandId}/", ct))
        {
            if (container.GetBlobClient(blob.Name).Uri.AbsoluteUri != keepUrl)
                await container.DeleteBlobIfExistsAsync(blob.Name, cancellationToken: ct);
        }
    }

    private async Task<BlobContainerClient> EnsureContainerAsync(CancellationToken ct)
    {
        var container = service.GetBlobContainerClient(Container);
        if (_containerExists)
            return container;

        await _ready.WaitAsync(ct);
        try
        {
            if (!_containerExists)
            {
                await container.CreateIfNotExistsAsync(PublicAccessType.Blob, cancellationToken: ct);
                _containerExists = true;
            }
        }
        finally
        {
            _ready.Release();
        }
        return container;
    }
}

/// <summary>No storage account is set up: logos cannot be uploaded (an Admin can still set an address by hand).</summary>
public sealed class UnconfiguredBrandLogoStore : IBrandLogoStore
{
    public bool IsConfigured => false;

    public Task<string> SaveAsync(int brandId, byte[] webp, CancellationToken ct) =>
        throw new InvalidOperationException("Brand logos are not configured.");

    public Task DeleteOthersAsync(int brandId, string keepUrl, CancellationToken ct) => Task.CompletedTask;
}

public static class BrandLogoSetup
{
    public static void AddBrandLogoStore(this IServiceCollection services, BlobServiceClient? blobs)
    {
        if (blobs is not null)
            services.AddSingleton<IBrandLogoStore>(new BlobBrandLogoStore(blobs));
        else
            services.AddSingleton<IBrandLogoStore, UnconfiguredBrandLogoStore>();
    }
}

/// <summary>Checks an uploaded logo and makes the stored version. See docs/workflows/admin.md ("Brands and logos").</summary>
public static class BrandLogoImages
{
    public const int MinBytes = 100;
    public const int MaxBytes = 1024 * 1024;
    public const int MinSidePixels = 32;
    public const int MaxSidePixels = 5_000;

    /// <summary>The stored logo fits in this square; its shape is kept (most logos are wide).</summary>
    public const int Box = 512;

    /// <returns>The logo as WebP (transparency kept), no larger than <see cref="Box"/> on either side, or why it cannot be used.</returns>
    public static Result<byte[]> Process(byte[] data)
    {
        using var codec = SKCodec.Create(new SKMemoryStream(data));
        if (codec is null)
            return Invalid("The logo could not be read as an image.");

        var (width, height) = (codec.Info.Width, codec.Info.Height);
        if (Math.Min(width, height) < MinSidePixels)
            return Invalid($"The logo must be at least {MinSidePixels} pixels on each side.");
        if (Math.Max(width, height) > MaxSidePixels)
            return Invalid($"The logo must be at most {MaxSidePixels} pixels on each side.");

        using var decoded = SKBitmap.Decode(codec);
        if (decoded is null)
            return Invalid("The logo could not be read as an image.");

        var scale = Math.Min(1.0, (double)Box / Math.Max(width, height));
        var size = new SKImageInfo(Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)),
            SKColorType.Rgba8888, SKAlphaType.Premul);
        using var resized = decoded.Resize(size, new SKSamplingOptions(SKCubicResampler.Mitchell))
            ?? throw new InvalidOperationException("The logo could not be resized.");
        using var image = SKImage.FromBitmap(resized);
        using var encoded = image.Encode(SKEncodedImageFormat.Webp, 90);
        return Result<byte[]>.Success(encoded.ToArray());
    }

    private static Result<byte[]> Invalid(string message) => Result<byte[]>.Failure(Error.Validation("Logo", message));
}

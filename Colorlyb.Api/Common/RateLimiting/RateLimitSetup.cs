using System.Threading.RateLimiting;
using Colorlyb.Api.Common.Identity;

namespace Colorlyb.Api.Common.RateLimiting;

/// <summary>Limits for routes that cost money or heavy database work per call. See docs/architecture/rate-limiting-and-cors.md.</summary>
public static class RateLimitSetup
{
    public const string IdentifyPaint = "identify-paint";
    public const string ReindexSearch = "reindex";
    public const string AvatarUpload = "avatar-upload";
    public const string MatchColor = "match-color";

    public static void AddColorlybRateLimiting(this IServiceCollection services) =>
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            // One billed OCR call per request, so 10 a minute for each signed-in user.
            options.AddPolicy(IdentifyPaint, context =>
                RateLimitPartition.GetSlidingWindowLimiter(
                    context.User.IsSignedInUser() ? context.User.UserId() : "anonymous",
                    _ => new SlidingWindowRateLimiterOptions
                    {
                        PermitLimit = 10,
                        Window = TimeSpan.FromMinutes(1),
                        SegmentsPerWindow = 4,
                    }));

            // Open to anyone and each call runs a ΔE2000 scan of the catalog: 20 a minute per user, or per IP address when
            // signed out, so one script cannot hold the database while other visitors on the same network are unaffected.
            options.AddPolicy(MatchColor, context =>
                RateLimitPartition.GetSlidingWindowLimiter(
                    context.User.IsSignedInUser()
                        ? "user:" + context.User.UserId()
                        : "ip:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown"),
                    _ => new SlidingWindowRateLimiterOptions
                    {
                        PermitLimit = 20,
                        Window = TimeSpan.FromMinutes(1),
                        SegmentsPerWindow = 4,
                    }));

            // Each upload resizes a photo and writes two blobs, so a low limit bounds the work of someone retrying in a loop.
            options.AddPolicy(AvatarUpload, context =>
                RateLimitPartition.GetSlidingWindowLimiter(
                    context.User.IsSignedInUser() ? context.User.UserId() : "anonymous",
                    _ => new SlidingWindowRateLimiterOptions
                    {
                        PermitLimit = 5,
                        Window = TimeSpan.FromMinutes(1),
                        SegmentsPerWindow = 4,
                    }));

            // A full rebuild of the search index reads the whole catalog. A break-glass tool, so the limit only stops a double click.
            options.AddPolicy(ReindexSearch, context =>
                RateLimitPartition.GetSlidingWindowLimiter(
                    context.User.IsSignedInUser() ? context.User.UserId() : "anonymous",
                    _ => new SlidingWindowRateLimiterOptions
                    {
                        PermitLimit = 1,
                        Window = TimeSpan.FromMinutes(5),
                        SegmentsPerWindow = 1,
                    }));
        });
}

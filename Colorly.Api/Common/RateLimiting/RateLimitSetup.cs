using System.Threading.RateLimiting;
using Colorly.Api.Common.Identity;

namespace Colorly.Api.Common.RateLimiting;

/// <summary>Limits for routes that cost money per call. See docs/architecture/rate-limiting-and-cors.md.</summary>
public static class RateLimitSetup
{
    public const string IdentifyPaint = "identify-paint";

    public static void AddColorlyRateLimiting(this IServiceCollection services) =>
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
        });
}

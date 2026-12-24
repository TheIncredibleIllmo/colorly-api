using System.Threading.RateLimiting;
using Colorly.Api.Common.Hosting;
using Colorly.Api.Common.Identity;

namespace Colorly.Api.Common.RateLimiting;

/// <summary>
/// One general limit for every route, and lower ones for routes that cost money or heavy database work per call.
/// See docs/architecture/rate-limiting-and-cors.md.
/// </summary>
public static class RateLimitSetup
{
    public const string IdentifyPaint = "identify-paint";
    public const string ReindexSearch = "reindex";
    public const string AvatarUpload = "avatar-upload";
    public const string MatchColor = "match-color";
    public const string MatchColors = "match-colors";
    public const string ProjectPhoto = "project-photo";

    /// <summary>Requests a minute for each signed-in user, all routes together.</summary>
    public const string UserSetting = "RateLimits:UserPerMinute";

    /// <summary>Requests a minute for each signed-out address, all routes together.</summary>
    public const string VisitorSetting = "RateLimits:VisitorPerMinute";

    /// <summary>A quarter of the minute: room comes back one segment at a time. A sliding window cannot tell the exact wait.</summary>
    private const string RetryAfterSeconds = "15";

    private const int DefaultUserLimit = 200;
    private const int DefaultVisitorLimit = 120;

    public static void AddColorlyRateLimiting(this WebApplicationBuilder builder)
    {
        // A laptop and the browser tests come from one address, so the general limit is for deployed environments.
        var general = !builder.Environment.IsDevelopment();
        var userLimit = builder.Configuration.GetValue(UserSetting, DefaultUserLimit);
        var visitorLimit = builder.Configuration.GetValue(VisitorSetting, DefaultVisitorLimit);

        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, ct) =>
            {
                context.HttpContext.Response.Headers.RetryAfter = RetryAfterSeconds;
                await TypedResults.Problem("Too many requests. Wait a moment and try again.", statusCode: StatusCodes.Status429TooManyRequests)
                    .ExecuteAsync(context.HttpContext);
            };

            if (general)
                options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                    context.Request.Path.StartsWithSegments("/health") // Azure's own probes
                        ? RateLimitPartition.GetNoLimiter("health")
                        : PerMinute(Caller(context), context.User.IsSignedInUser() ? userLimit : visitorLimit));

            // One billed OCR call per request.
            options.AddPolicy(IdentifyPaint, context => PerMinute(Caller(context), 10));

            // Each call compares a color with the whole catalog (harmonies are open to anyone): one script must not hold the server.
            options.AddPolicy(MatchColor, context => PerMinute(Caller(context), 20));

            // The color wheel and a photo's colors ask again after every change, so it is higher; the colors are compared in memory.
            options.AddPolicy(MatchColors, context => PerMinute(Caller(context), 60));

            // A project can take several photos in one go; each is resized and written twice.
            options.AddPolicy(ProjectPhoto, context => PerMinute(Caller(context), 12));

            // Each upload resizes a photo and writes two blobs.
            options.AddPolicy(AvatarUpload, context => PerMinute(Caller(context), 5));

            // A full rebuild of the search index reads the whole catalog. A break-glass tool, so the limit only stops a double click.
            options.AddPolicy(ReindexSearch, context => Sliding(Caller(context), 1, TimeSpan.FromMinutes(5), segments: 1));
        });
    }

    /// <summary>The user when signed in, otherwise the visitor's address, so one visitor's limit does not affect another's.</summary>
    private static string Caller(HttpContext context) =>
        context.User.IsSignedInUser()
            ? "user:" + context.User.UserId()
            : "ip:" + AzureHosting.VisitorKey(context.Connection.RemoteIpAddress);

    private static RateLimitPartition<string> PerMinute(string key, int limit) => Sliding(key, limit, TimeSpan.FromMinutes(1), segments: 4);

    private static RateLimitPartition<string> Sliding(string key, int limit, TimeSpan window, int segments) =>
        RateLimitPartition.GetSlidingWindowLimiter(key, _ => new SlidingWindowRateLimiterOptions
        {
            PermitLimit = limit,
            Window = window,
            SegmentsPerWindow = segments,
        });
}

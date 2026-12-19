namespace Colorlyb.Api.Common.Cors;

/// <summary>
/// The browsers allowed to call the API: an explicit list of origins, never a wildcard. See
/// docs/architecture/rate-limiting-and-cors.md.
/// </summary>
public static class CorsSetup
{
    public const string Section = "Cors:AllowedOrigins";

    /// <summary>The local web app (colorlyb-web, <c>npm run dev</c>). Always allowed in Development, with its port.</summary>
    public const string LocalWebOrigin = "http://localhost:3000";

    /// <summary>
    /// The configured origins, plus <see cref="LocalWebOrigin"/> in Development. Throws when an origin is a wildcard or not
    /// written as scheme and host (and port) alone, so a typo fails at start-up instead of silently blocking the web app.
    /// </summary>
    public static IReadOnlyList<string> AllowedOrigins(IConfiguration configuration, bool isDevelopment)
    {
        var origins = (configuration.GetSection(Section).Get<string[]>() ?? [])
            .Select(origin => origin.Trim())
            .Where(origin => origin.Length > 0)
            .ToList();
        if (isDevelopment)
            origins.Add(LocalWebOrigin);

        foreach (var origin in origins)
        {
            var valid = Uri.TryCreate(origin, UriKind.Absolute, out var uri)
                && uri.Scheme is "http" or "https"
                && uri.AbsolutePath == "/"
                && origin == uri.GetLeftPart(UriPartial.Authority)
                && !origin.Contains('*');
            if (!valid)
                throw new InvalidOperationException(
                    $"'{Section}' has '{origin}'. An origin is a scheme, host and optional port with no path, trailing slash or wildcard, such as '{LocalWebOrigin}'.");
        }

        return [.. origins.Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    public static void AddColorlybCors(this WebApplicationBuilder builder)
    {
        var origins = AllowedOrigins(builder.Configuration, builder.Environment.IsDevelopment());
        builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
            .WithOrigins([.. origins])
            .AllowAnyHeader()
            .AllowAnyMethod()
            // A browser script can only read these response headers when they are exposed.
            .WithExposedHeaders("ETag", "Retry-After")
            .SetPreflightMaxAge(TimeSpan.FromHours(1))));
    }
}

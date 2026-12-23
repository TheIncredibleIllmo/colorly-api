namespace Colorly.Api.Common.Hosting;

/// <summary>Response headers that tell a browser to be strict with the API's answers.</summary>
public static class SecurityHeaders
{
    private const string OneYear = "max-age=31536000";

    public static void UseSecurityHeaders(this WebApplication app)
    {
        var https = app.Configuration.IsHostedInAzure(); // a laptop serves plain http
        app.Use((context, next) =>
        {
            // On starting, because the exception handler clears the headers set before it.
            context.Response.OnStarting(() =>
            {
                var headers = context.Response.Headers;
                headers.XContentTypeOptions = "nosniff";
                headers["Referrer-Policy"] = "no-referrer";
                headers.XFrameOptions = "DENY";
                if (https)
                    headers.StrictTransportSecurity = OneYear;
                return Task.CompletedTask;
            });
            return next(context);
        });
    }
}

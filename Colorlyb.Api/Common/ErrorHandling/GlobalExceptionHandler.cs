using Microsoft.AspNetCore.Diagnostics;

namespace Colorlyb.Api.Common.ErrorHandling;

/// <summary>Catches what a Result and the validators do not: unreadable requests, bugs and outages that outlast the retries.</summary>
public sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        IResult result;
        if (exception is BadHttpRequestException badRequest)
        {
            // Unreadable body or missing required field; minimal APIs throw this in Development.
            result = TypedResults.Problem("The request could not be read.", statusCode: badRequest.StatusCode);
        }
        else
        {
            logger.LogError(exception, "Unhandled exception on {Path}", context.Request.Path);
            result = TypedResults.Problem("An unexpected error occurred.", statusCode: StatusCodes.Status500InternalServerError);
        }

        await result.ExecuteAsync(context);
        return true;
    }
}

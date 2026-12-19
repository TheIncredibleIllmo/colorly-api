using Colorlyb.Api.Common.Results;

namespace Colorlyb.Api.Common.Extensions;

public static class ResultExtensions
{
    /// <summary>204 on success, the usual problem response otherwise.</summary>
    public static IResult ToNoContentResult(this Result<Unit> result) =>
        result.IsSuccess ? TypedResults.NoContent() : result.ToHttpResult();

    public static IResult ToHttpResult<T>(this Result<T> result, int successStatus = StatusCodes.Status200OK)
    {
        if (result.IsSuccess)
            return TypedResults.Json(result.Value, statusCode: successStatus);

        var error = result.Error!.Value;
        return error.Type switch
        {
            ErrorType.Validation => TypedResults.ValidationProblem(
                new Dictionary<string, string[]> { [error.Code] = [error.Message] }),
            ErrorType.NotFound => TypedResults.Problem(error.Message, statusCode: StatusCodes.Status404NotFound),
            ErrorType.Conflict => TypedResults.Problem(error.Message, statusCode: StatusCodes.Status409Conflict),
            ErrorType.Unauthorized => TypedResults.Problem(error.Message, statusCode: StatusCodes.Status403Forbidden),
            ErrorType.Unavailable => TypedResults.Problem(error.Message, statusCode: StatusCodes.Status503ServiceUnavailable),
            _ => TypedResults.Problem("An unexpected error occurred.", statusCode: StatusCodes.Status500InternalServerError)
        };
    }
}

// The one Result-to-HTTP mapping, shared by Minimal API endpoints and controllers. Success: the callback, else 204
// (no value) or 200 with the value. Failure: ProblemDetails with a stable "code"; validation lists errors per field.
// Copy into Infrastructure/Http/.
using Project.Api.Domain.Common;

namespace Project.Api.Infrastructure.Http;

public static class ResultHttp
{
    public static IResult ToHttpResult(this Result result, Func<IResult>? onSuccess = null) =>
        result.IsSuccess ? onSuccess?.Invoke() ?? TypedResults.NoContent() : Problem(result.Error!);

    public static IResult ToHttpResult<T>(this Result<T> result, Func<T, IResult>? onSuccess = null) =>
        result.IsSuccess ? onSuccess?.Invoke(result.Value!) ?? TypedResults.Ok(result.Value) : Problem(result.Error!);

    private static IResult Problem(Error error)
    {
        var extensions = new Dictionary<string, object?> { ["code"] = error.Code };

        if (error.ValidationErrors is not null)
            return TypedResults.ValidationProblem(error.ValidationErrors, detail: error.Message, extensions: extensions);

        return TypedResults.Problem(
            detail: error.Message,
            statusCode: error.Type switch
            {
                ErrorType.Validation or ErrorType.Failure => StatusCodes.Status400BadRequest,
                ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
                ErrorType.Forbidden => StatusCodes.Status403Forbidden,
                ErrorType.NotFound => StatusCodes.Status404NotFound,
                ErrorType.Conflict => StatusCodes.Status409Conflict,
                _ => StatusCodes.Status500InternalServerError,
            },
            extensions: extensions);
    }
}

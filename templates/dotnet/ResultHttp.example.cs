// The one Result-to-HTTP mapping, shared by Minimal API endpoints and controllers. Success: 204 (no value), 200 with
// the value, or 201 from ToCreated. Failure: ProblemDetails with a stable "code"; validation lists errors per field.
// The return types are typed, so OpenAPI documents each endpoint without .Produces calls.
// Copy into Infrastructure/Http/.
using System.Reflection;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;
using Project.Api.Domain.Common;

namespace Project.Api.Infrastructure.Http;

public static class ResultHttp
{
    public static Results<NoContent, ApiProblem> ToHttpResult(this Result result) =>
        result.IsSuccess ? TypedResults.NoContent() : new ApiProblem(result.Error!);

    public static Results<Ok<T>, ApiProblem> ToHttpResult<T>(this Result<T> result) =>
        result.IsSuccess ? TypedResults.Ok(result.Value) : new ApiProblem(result.Error!);

    public static Results<Created<T>, ApiProblem> ToCreated<T>(this Result<T> result, Func<T, string> location) =>
        result.IsSuccess ? TypedResults.Created(location(result.Value!), result.Value) : new ApiProblem(result.Error!);
}

public sealed class ApiProblem(Error error) : IResult, IEndpointMetadataProvider
{
    public Task ExecuteAsync(HttpContext httpContext)
    {
        var extensions = new Dictionary<string, object?> { ["code"] = error.Code };

        IResult problem = error.ValidationErrors is not null
            ? TypedResults.ValidationProblem(error.ValidationErrors, detail: error.Message, extensions: extensions)
            : TypedResults.Problem(detail: error.Message, extensions: extensions, statusCode: error.Type switch
            {
                ErrorType.Validation or ErrorType.Failure => StatusCodes.Status400BadRequest,
                ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
                ErrorType.Forbidden => StatusCodes.Status403Forbidden,
                ErrorType.NotFound => StatusCodes.Status404NotFound,
                ErrorType.Conflict => StatusCodes.Status409Conflict,
                ErrorType.TooManyRequests => StatusCodes.Status429TooManyRequests,
                _ => StatusCodes.Status500InternalServerError,
            });
        return problem.ExecuteAsync(httpContext);
    }

    static void IEndpointMetadataProvider.PopulateMetadata(MethodInfo method, EndpointBuilder builder)
    {
        builder.Metadata.Add(new ProducesResponseTypeMetadata(400, typeof(HttpValidationProblemDetails), ["application/problem+json"]));
        foreach (var status in (int[])[404, 409])
            builder.Metadata.Add(new ProducesResponseTypeMetadata(status, typeof(ProblemDetails), ["application/problem+json"]));
    }
}

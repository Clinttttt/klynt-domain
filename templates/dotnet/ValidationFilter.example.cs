using FluentValidation;

namespace Project.Api.Infrastructure.Http;

internal sealed class ValidationFilter<TRequest>(IValidator<TRequest> validator) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var bindingFailed = context.HttpContext.Response.StatusCode >= StatusCodes.Status400BadRequest;
        if (bindingFailed) return await next(context);

        var request = context.Arguments.OfType<TRequest>().Single();
        var result = await validator.ValidateAsync(request, context.HttpContext.RequestAborted);
        return result.IsValid ? await next(context) : TypedResults.ValidationProblem(
            result.ToDictionary(), extensions: [new("code", "Validation.Failed")]);
    }
}

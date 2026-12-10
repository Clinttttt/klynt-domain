// Validation for a Minimal API project without a mediator (with one, ValidationBehavior in Messaging.example.cs
// does this). Runs the request's FluentValidation validator; invalid input returns 400 with errors per field and the
// handler never runs. Copy into Infrastructure/Http/. Packages: FluentValidation, FluentValidation.DependencyInjectionExtensions.
// Register once:
//   builder.Services.AddValidatorsFromAssemblyContaining<Program>(includeInternalTypes: true);
//   ValidatorOptions.Global.PropertyNameResolver = (_, member, _) => member is null ? null : JsonNamingPolicy.CamelCase.ConvertName(member.Name);
//   (System.Text.Json; error keys then match the JSON field names, so clients map them onto form fields)
// Per endpoint:  .AddEndpointFilter<ValidationFilter<Command>>()
using FluentValidation;

namespace Project.Api.Infrastructure.Http;

internal sealed class ValidationFilter<TRequest>(IValidator<TRequest> validator) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        // Filters also run after a failed bind (status already 400, argument missing); ASP.NET answers that request.
        if (context.HttpContext.Response.StatusCode >= StatusCodes.Status400BadRequest) return await next(context);

        var request = context.Arguments.OfType<TRequest>().Single();
        var result = await validator.ValidateAsync(request, context.HttpContext.RequestAborted);
        return result.IsValid ? await next(context) : TypedResults.ValidationProblem(
            result.ToDictionary(), extensions: [new("code", "Validation.Failed")]);
    }
}

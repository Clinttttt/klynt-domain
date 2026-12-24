using System.Text.Json;
using FluentValidation;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Project.Api.Abstractions;
using Project.Api.Infrastructure.Http;

namespace Project.Api.DependencyInjection;

internal static class ApplicationServices
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var assembly = typeof(Program).Assembly;

        services.AddEndpoints(assembly);
        foreach (var handler in assembly.DefinedTypes.Where(type => type is { Name: "Handler", IsClass: true, IsAbstract: false }))
            services.TryAddScoped(handler);   // one Handler per use case, so a new one edits no shared file

        services.AddValidatorsFromAssembly(assembly, includeInternalTypes: true);
        ValidatorOptions.Global.PropertyNameResolver = (_, member, _) =>   // error keys match the JSON field names
            member is null ? null : JsonNamingPolicy.CamelCase.ConvertName(member.Name);

        services.AddProblemDetails();
        services.AddExceptionHandler<GlobalExceptionHandler>();
        services.AddSingleton(TimeProvider.System);
        services.AddOpenApi(options => options.CreateSchemaReferenceId = type =>   // short names repeat: OrdersCreateCommand
            OpenApiOptions.CreateDefaultSchemaReferenceId(type) is { } id
            && type.Type.Namespace?.Split([".Modules.", ".Features."], StringSplitOptions.None) is [_, var module, var useCase]
                ? module + useCase + id
                : OpenApiOptions.CreateDefaultSchemaReferenceId(type));
        return services;
    }
}

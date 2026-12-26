using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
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
        foreach (var type in assembly.DefinedTypes)
            if (type is { Name: "Handler", IsClass: true, IsAbstract: false }) services.TryAddScoped(type);

        services.AddValidatorsFromAssembly(assembly, includeInternalTypes: true);
        ValidatorOptions.Global.PropertyNameResolver = (_, member, _) =>
            member is null ? null : JsonNamingPolicy.CamelCase.ConvertName(member.Name);

        services.AddProblemDetails();
        services.AddExceptionHandler<GlobalExceptionHandler>();
        services.AddSingleton(TimeProvider.System);
        services.AddOpenApi(options => options.CreateSchemaReferenceId = SchemaIdWithModuleAndUseCase);
        return services;
    }

    private static string? SchemaIdWithModuleAndUseCase(JsonTypeInfo type)
    {
        var id = OpenApiOptions.CreateDefaultSchemaReferenceId(type);
        var parts = type.Type.Namespace?.Split([".Modules.", ".Features."], StringSplitOptions.None);
        return id is not null && parts is [_, var module, var useCase] ? module + useCase + id : id;
    }
}

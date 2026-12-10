// One IEndpoint per use case, found by an assembly scan, so a new one edits no shared file.
// Copy into Abstractions/. Program.cs: builder.Services.AddEndpoints(typeof(Program).Assembly); ... app.MapEndpoints();
// Short type names (Command, Query) repeat across use cases; prefix OpenAPI schema ids with module and use case (OrdersCreateCommand):
//   builder.Services.AddOpenApi(options => options.CreateSchemaReferenceId = type =>
//       OpenApiOptions.CreateDefaultSchemaReferenceId(type) is { } id
//       && type.Type.Namespace?.Split([".Modules.", ".Features."], StringSplitOptions.None) is [_, var module, var useCase]
//           ? module + useCase + id
//           : OpenApiOptions.CreateDefaultSchemaReferenceId(type));
//   Swashbuckle: options.CustomSchemaIds(type => type.FullName);
using System.Reflection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Project.Api.Abstractions;

public interface IEndpoint
{
    void MapEndpoint(IEndpointRouteBuilder app);
}

public static class EndpointExtensions
{
    public static IServiceCollection AddEndpoints(this IServiceCollection services, Assembly assembly)
    {
        services.TryAddEnumerable(assembly.DefinedTypes
            .Where(type => type is { IsAbstract: false, IsInterface: false } && type.IsAssignableTo(typeof(IEndpoint)))
            .Select(type => ServiceDescriptor.Transient(typeof(IEndpoint), type)));

        return services;
    }

    public static WebApplication MapEndpoints(this WebApplication app)
    {
        foreach (var endpoint in app.Services.GetRequiredService<IEnumerable<IEndpoint>>())
            endpoint.MapEndpoint(app);

        return app;
    }
}

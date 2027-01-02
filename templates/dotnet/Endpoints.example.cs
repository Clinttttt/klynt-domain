using FluentValidation;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Project.Common.Web;

public interface IEndpoint
{
    void MapEndpoint(IEndpointRouteBuilder app);
}

public static class ModuleExtensions
{
    public static IServiceCollection AddUseCases(this IServiceCollection services, Type module)
    {
        foreach (Type type in ClassesIn(module))
        {
            if (type.Name.EndsWith("Handler", StringComparison.Ordinal))
            {
                services.TryAddScoped(type);
            }
        }

        return services.AddValidatorsFromAssembly(
            module.Assembly, filter: found => IsIn(module, found.ValidatorType), includeInternalTypes: true);
    }

    public static IEndpointRouteBuilder MapEndpoints(this IEndpointRouteBuilder app, Type module)
    {
        foreach (Type endpoint in ClassesIn(module).Where(type => type.IsAssignableTo(typeof(IEndpoint))))
        {
            ((IEndpoint)Activator.CreateInstance(endpoint)!).MapEndpoint(app);
        }

        return app;
    }

    private static IEnumerable<Type> ClassesIn(Type module) =>
        module.Assembly.GetTypes().Where(type => type is { IsClass: true, IsAbstract: false } && IsIn(module, type));

    private static bool IsIn(Type module, Type type) =>
        type.Namespace == module.Namespace
        || type.Namespace?.StartsWith($"{module.Namespace}.", StringComparison.Ordinal) is true;
}

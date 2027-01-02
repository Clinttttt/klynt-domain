using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Project.Common.Auth;

public sealed record RolePermissions(string Role, string[] Permissions);

public sealed class PermissionAuthorizeAttribute(string permission)
    : AuthorizeAttribute, IAuthorizationRequirement, IAuthorizationRequirementData
{
    public string RequiredPermission { get; } = permission;

    public IEnumerable<IAuthorizationRequirement> GetRequirements() { yield return this; }
}

public sealed class PermissionAuthorizationHandler(IEnumerable<RolePermissions> roles)
    : AuthorizationHandler<PermissionAuthorizeAttribute>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context, PermissionAuthorizeAttribute requirement)
    {
        if (roles.Any(role => role.Permissions.Contains(requirement.RequiredPermission)
            && context.User.IsInRole(role.Role)))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}

public static class PermissionExtensions
{
    public static IServiceCollection AddPermissions(this IServiceCollection services, RolePermissions[] roles)
    {
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IAuthorizationHandler, PermissionAuthorizationHandler>());
        foreach (RolePermissions role in roles)
        {
            services.AddSingleton(role);
        }

        return services;
    }

    public static TBuilder RequirePermission<TBuilder>(this TBuilder endpoint, string permission)
        where TBuilder : IEndpointConventionBuilder =>
        endpoint.RequireAuthorization(new PermissionAuthorizeAttribute(permission));
}

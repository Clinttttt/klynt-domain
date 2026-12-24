// Permission-based authorization: one place says which role holds which "module.action" permission, and each endpoint
// requires one. IsInRole reads the claim type that the sign-in sets as its role claim, such as "roles" from an outside identity provider.
// Copy into Infrastructure/Authentication/. Roles is the starter's, in Modules/Accounts/Domain; a project without it needs its own.
// Register: services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();
// Endpoint:   .RequireAuthorization(new PermissionAuthorizeAttribute(Permissions.OrdersUpdate))
// Controller: [PermissionAuthorize(Permissions.OrdersUpdate)]
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Project.Api.Modules.Accounts.Domain;

namespace Project.Api.Infrastructure.Authentication;

public static class Permissions
{
    public const string OrdersView = "orders.view";
    public const string OrdersUpdate = "orders.update";

    private static readonly Dictionary<string, string[]> ByRole = new()
    {
        [Roles.Admin] = [OrdersView, OrdersUpdate],
        [Roles.User] = [OrdersView],
    };

    public static bool Holds(ClaimsPrincipal user, string permission) =>
        ByRole.Any(role => role.Value.Contains(permission) && user.IsInRole(role.Key));
}

public sealed class PermissionAuthorizeAttribute(string permission)
    : AuthorizeAttribute, IAuthorizationRequirement, IAuthorizationRequirementData
{
    public string RequiredPermission { get; } = permission;

    public IEnumerable<IAuthorizationRequirement> GetRequirements() { yield return this; }
}

public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionAuthorizeAttribute>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionAuthorizeAttribute requirement)
    {
        if (Permissions.Holds(context.User, requirement.RequiredPermission))
            context.Succeed(requirement);

        return Task.CompletedTask;
    }
}

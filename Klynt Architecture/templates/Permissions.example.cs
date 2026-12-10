// Permission-based authorization: one place says which role holds which "module.action" permission, and each endpoint
// requires one. It reads the role claim, so it works with the starter's sign-in and with an outside identity provider.
// Copy into Infrastructure/Authentication/.
// Register: services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();
// Endpoint:   .RequireAuthorization(new PermissionAuthorizeAttribute(Permissions.OrdersUpdate))
// Controller: [PermissionAuthorize(Permissions.OrdersUpdate)]
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;

namespace Project.Api.Infrastructure.Authentication;

public static class Permissions
{
    public const string OrdersView = "orders.view";
    public const string OrdersUpdate = "orders.update";

    private static readonly Dictionary<string, string[]> ByRole = new()
    {
        ["Admin"] = [OrdersView, OrdersUpdate],
        ["User"] = [OrdersView],
    };

    public static bool Holds(string role, string permission) => ByRole.TryGetValue(role, out var held) && held.Contains(permission);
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
        if (context.User.FindAll(ClaimTypes.Role).Any(role => Permissions.Holds(role.Value, requirement.RequiredPermission)))
            context.Succeed(requirement);

        return Task.CompletedTask;
    }
}

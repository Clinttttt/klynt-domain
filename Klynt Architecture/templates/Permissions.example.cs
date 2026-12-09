// Permission-based authorization: each role maps to "module.action" permissions in one place, the permissions travel
// as claims in the access token, and each endpoint requires one permission. Copy into Infrastructure/Authentication/.
// Register: builder.Services.AddAuthorization(); builder.Services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();
// Endpoint:   .RequireAuthorization(new PermissionAuthorizeAttribute(Modules.Orders, Permissions.Update))
// Controller: [PermissionAuthorize(Modules.Orders, Permissions.Update)]
using Microsoft.AspNetCore.Authorization;

namespace Project.Api.Infrastructure.Authentication;

public static class Modules
{
    public const string Orders = "orders";
}

public static class Permissions
{
    public const string View = "view";
    public const string Create = "create";
    public const string Update = "update";
    public const string Delete = "delete";
}

public static class CustomClaimTypes
{
    public const string Permission = "permission";
}

public static class RolePermissions
{
    private static readonly Dictionary<string, string[]> ByRole = new()
    {
        ["Owner"] = [Of(Modules.Orders, Permissions.View), Of(Modules.Orders, Permissions.Create),
                     Of(Modules.Orders, Permissions.Update), Of(Modules.Orders, Permissions.Delete)],
        ["Viewer"] = [Of(Modules.Orders, Permissions.View)],
    };

    public static IReadOnlyList<string> For(string role) => ByRole.GetValueOrDefault(role) ?? [];

    public static string Of(string module, string permission) => $"{module}.{permission}";
}

public sealed class PermissionAuthorizeAttribute(string module, string permission)
    : AuthorizeAttribute, IAuthorizationRequirement, IAuthorizationRequirementData
{
    public string RequiredPermission { get; } = RolePermissions.Of(module, permission);

    public IEnumerable<IAuthorizationRequirement> GetRequirements() { yield return this; }
}

public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionAuthorizeAttribute>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionAuthorizeAttribute requirement)
    {
        if (context.User.HasClaim(CustomClaimTypes.Permission, requirement.RequiredPermission))
            context.Succeed(requirement);

        return Task.CompletedTask;
    }
}

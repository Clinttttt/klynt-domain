using Project.Api.Common.Auth;
using Project.Api.Modules.Accounts.Contracts;

namespace Project.Api.Modules.Orders;

internal static class Permissions
{
    public const string View = "orders.view";
    public const string Update = "orders.update";

    public static readonly RolePermissions[] ByRole =
    [
        new(Roles.Admin, [View, Update]),
        new(Roles.User, [View]),
    ];
}

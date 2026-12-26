using System.Security.Claims;
using Project.Api.Modules.Accounts.Domain.Accounts;

namespace Project.Api.Modules.Accounts.Features.Authentication;

internal sealed record AccountResponse(Guid Id, string Username, string Role)
{
    public static AccountResponse From(Account account) => new(account.Id, account.Username, account.Role);

    public static AccountResponse From(ClaimsPrincipal user) => new(
        Guid.Parse(user.FindFirstValue("sub")!),
        user.FindFirstValue("name")!,
        user.FindFirstValue("role")!);
}

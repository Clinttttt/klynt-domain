using Project.Api.Modules.Accounts.Domain;

namespace Project.Api.Modules.Accounts.Shared;

internal sealed record AccountResponse(Guid Id, string Username, string Role)
{
    public static AccountResponse From(Account account) => new(account.Id, account.Username, account.Role);
}

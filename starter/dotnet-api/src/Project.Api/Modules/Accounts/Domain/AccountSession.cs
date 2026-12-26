using Project.Api.Domain.Common;

namespace Project.Api.Modules.Accounts.Domain;

internal sealed class AccountSession : BaseEntity
{
    private static readonly TimeSpan MaxAge = TimeSpan.FromDays(30);

    private AccountSession() { }

    public Guid AccountId { get; private set; }
    public Account Account { get; private set; } = null!;
    public DateTimeOffset ExpiresAt { get; private set; }

    public static AccountSession Start(Guid accountId, DateTimeOffset now) =>
        new() { AccountId = accountId, ExpiresAt = now + MaxAge };
}

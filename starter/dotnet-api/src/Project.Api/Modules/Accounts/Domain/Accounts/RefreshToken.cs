using System.Security.Cryptography;
using System.Text;
using Project.Api.Common.Domain;

namespace Project.Api.Modules.Accounts.Domain.Accounts;

internal sealed class RefreshToken : BaseEntity
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    private RefreshToken() { }

    public Guid AccountId { get; private set; }
    public Account Account { get; private set; } = null!;
    public string TokenHash { get; private set; } = "";
    public DateTimeOffset ExpiresAt { get; private set; }

    public static RefreshToken Create(Guid accountId, string token, DateTimeOffset now) =>
        new() { AccountId = accountId, TokenHash = Hash(token), ExpiresAt = now + Lifetime };

    public static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public void ReplaceWith(string token, DateTimeOffset now)
    {
        TokenHash = Hash(token);
        ExpiresAt = now + Lifetime;
    }
}

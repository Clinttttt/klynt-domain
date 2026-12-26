using System.Security.Cryptography;
using System.Text;
using Project.Api.Common.Domain;

namespace Project.Api.Modules.Users.Domain.Users;

internal sealed class RefreshToken : BaseEntity
{
    private RefreshToken() { }

    public Guid UserId { get; private set; }
    public User User { get; private set; } = null!;
    public string TokenHash { get; private set; } = "";
    public DateTimeOffset ExpiresAt { get; private set; }

    public static RefreshToken Create(Guid userId, string token, DateTimeOffset expiresAt) =>
        new() { UserId = userId, TokenHash = Hash(token), ExpiresAt = expiresAt };

    public static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public void ReplaceWith(string token, DateTimeOffset expiresAt)
    {
        TokenHash = Hash(token);
        ExpiresAt = expiresAt;
    }
}

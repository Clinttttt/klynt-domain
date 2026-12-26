using Project.Api.Common.Domain;
using Project.Api.Modules.Accounts.Contracts;

namespace Project.Api.Modules.Accounts.Domain.Accounts;

internal sealed class Account : BaseEntity
{
    public const int UsernameMinLength = 3;
    public const int UsernameMaxLength = 32;
    public const int PasswordMinLength = 15;
    public const int PasswordMaxLength = 128;

    private Account() { }

    public string Username { get; private set; } = "";
    public string PasswordHash { get; private set; } = "";
    public string Role { get; private set; } = Roles.User;

    public static Account Register(string username, string passwordHash) =>
        new() { Username = Normalize(username), PasswordHash = passwordHash };

    public static string Normalize(string username) => username.ToLowerInvariant();

    public void ChangePasswordHash(string passwordHash) => PasswordHash = passwordHash;
}

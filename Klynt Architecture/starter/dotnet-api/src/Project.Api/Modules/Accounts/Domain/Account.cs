using Project.Api.Domain.Common;

namespace Project.Api.Modules.Accounts.Domain;

internal static class Roles
{
    public const string User = "User";
    public const string Admin = "Admin";
}

internal sealed class Account : BaseEntity
{
    public const int UsernameMinLength = 3;
    public const int UsernameMaxLength = 32;
    public const int PasswordMinLength = 15;   // NIST SP 800-63B-4 for a password without a second factor
    public const int PasswordMaxLength = 128;

    private Account() { }

    public string Username { get; private set; } = "";
    public string PasswordHash { get; private set; } = "";
    public string Role { get; private set; } = Roles.User;

    public static Account Register(string username, string passwordHash) =>
        new() { Username = Normalize(username), PasswordHash = passwordHash };

    public static string Normalize(string username) => username.ToLowerInvariant();

    public void ChangePasswordHash(string passwordHash) => PasswordHash = passwordHash;

    public void MakeAdmin() => Role = Roles.Admin;
}

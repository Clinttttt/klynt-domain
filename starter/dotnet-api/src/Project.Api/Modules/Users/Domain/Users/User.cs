using Project.Api.Common.Domain;
using Project.Api.Modules.Users.Contracts;

namespace Project.Api.Modules.Users.Domain.Users;

internal sealed class User : BaseEntity
{
    public const int UsernameMinLength = 3;
    public const int UsernameMaxLength = 32;
    public const int PasswordMinLength = 15;
    public const int PasswordMaxLength = 128;

    private User() { }

    public string Username { get; private set; } = "";
    public string PasswordHash { get; private set; } = "";
    public string Role { get; private set; } = Roles.User;

    public static User Register(string username, string passwordHash) =>
        new() { Username = Normalize(username), PasswordHash = passwordHash };

    public static string Normalize(string username) => username.ToLowerInvariant();

    public void ChangePasswordHash(string passwordHash) => PasswordHash = passwordHash;
}

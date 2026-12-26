using Project.Api.Common.Domain;

namespace Project.Api.Modules.Users.Domain.Users;

internal static class UserErrors
{
    public static readonly Error UsernameTaken =
        new("Users.UsernameTaken", "That username is already registered.", ErrorType.Conflict);

    public static readonly Error InvalidCredentials =
        new("Users.InvalidCredentials", "Invalid username or password.", ErrorType.Unauthorized);

    public static readonly Error InvalidRefreshToken =
        new("Users.InvalidRefreshToken", "Your sign-in has ended. Sign in again.", ErrorType.Unauthorized);

    public static readonly Error TooManyFailedLogins = new(
        "Users.TooManyFailedLogins",
        "Too many failed sign-ins for this username. Try again in 15 minutes.",
        ErrorType.TooManyRequests);

    public static Error NotFound(Guid id) => new("Users.NotFound", $"User {id} was not found.", ErrorType.NotFound);
}

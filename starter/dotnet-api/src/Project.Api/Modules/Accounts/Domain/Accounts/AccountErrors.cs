using Project.Api.Common.Domain;

namespace Project.Api.Modules.Accounts.Domain.Accounts;

internal static class AccountErrors
{
    public static readonly Error UsernameTaken =
        new("Accounts.UsernameTaken", "That username is already registered.", ErrorType.Conflict);

    public static readonly Error InvalidCredentials =
        new("Accounts.InvalidCredentials", "Invalid username or password.", ErrorType.Unauthorized);

    public static readonly Error InvalidRefreshToken =
        new("Accounts.InvalidRefreshToken", "Your sign-in has ended. Sign in again.", ErrorType.Unauthorized);

    public static readonly Error TooManyFailedSignIns = new(
        "Accounts.TooManyFailedSignIns",
        "Too many failed sign-ins for this username. Try again in 15 minutes.",
        ErrorType.TooManyRequests);
}

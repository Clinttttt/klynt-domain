using Project.Api.Domain.Common;

namespace Project.Api.Modules.Accounts.Domain;

internal static class AccountErrors
{
    public static readonly Error UsernameTaken =
        new("Accounts.UsernameTaken", "That username is already registered.", ErrorType.Conflict);

    // One error for an unknown username and a wrong password, so sign-in does not reveal which usernames exist.
    public static readonly Error InvalidCredentials =
        new("Accounts.InvalidCredentials", "Invalid username or password.", ErrorType.Unauthorized);

    public static readonly Error TooManyFailedSignIns =
        new("Accounts.TooManyFailedSignIns", "Too many failed sign-ins for this username. Try again in 15 minutes.", ErrorType.TooManyRequests);
}

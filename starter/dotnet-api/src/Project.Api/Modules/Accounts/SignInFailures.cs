using System.Threading.RateLimiting;

namespace Project.Api.Modules.Accounts;

// Failed sign-ins per username, known or not, so the 429 never tells whether an account exists. It slows guessing and never locks:
// after 5 failures the username waits out the rest of its 15 minutes.
// shortcut: counted in this server's memory, so each extra server allows 5 more; move the count to shared storage when that matters.
internal sealed class SignInFailures : IDisposable
{
    private readonly PartitionedRateLimiter<string> failures = PartitionedRateLimiter.Create<string, string>(username =>
        RateLimitPartition.GetFixedWindowLimiter(username, _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(15) }));

    public bool TooMany(string username)
    {
        using var lease = failures.AttemptAcquire(username, 0);   // asking for 0 permits only checks that one is left
        return !lease.IsAcquired;
    }

    public void Add(string username) => failures.AttemptAcquire(username).Dispose();

    public void Dispose() => failures.Dispose();
}

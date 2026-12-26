using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace Project.Api.Common.Web;

internal static class RateLimiting
{
    public const string AuthPolicy = "auth";

    public static IServiceCollection AddRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var attemptsPerMinute = configuration.GetValue("SignInAttemptsPerMinute", 30);
        var checksAtOnce = configuration.GetValue("PasswordChecksAtOnce", Environment.ProcessorCount);

        services.AddSingleton<FailedLogins>();
        return services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(AuthPolicy, http => AttemptsPerAddress(http, attemptsPerMinute));
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(
                http => PasswordChecksAtOnce(http, checksAtOnce));
        });
    }

    private static RateLimitPartition<IPAddress?> AttemptsPerAddress(HttpContext http, int perMinute) =>
        RateLimitPartition.GetFixedWindowLimiter(http.Connection.RemoteIpAddress, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = perMinute,
            Window = TimeSpan.FromMinutes(1),
        });

    private static RateLimitPartition<string> PasswordChecksAtOnce(HttpContext http, int limit)
    {
        var policy = http.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName;
        return policy == AuthPolicy
            ? RateLimitPartition.GetConcurrencyLimiter("password-checks", _ => new ConcurrencyLimiterOptions
            {
                PermitLimit = limit,
                QueueLimit = limit,
            })
            : RateLimitPartition.GetNoLimiter("");
    }
}

internal sealed class FailedLogins : IDisposable
{
    private readonly PartitionedRateLimiter<string> failures = PartitionedRateLimiter.Create<string, string>(username =>
        RateLimitPartition.GetFixedWindowLimiter(username, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromMinutes(15),
        }));

    public bool TooMany(string username)
    {
        using var check = failures.AttemptAcquire(username, permitCount: 0);
        return !check.IsAcquired;
    }

    public void Add(string username) => failures.AttemptAcquire(username).Dispose();

    public void Dispose() => failures.Dispose();
}

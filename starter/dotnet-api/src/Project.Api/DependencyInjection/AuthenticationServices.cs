using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Project.Api.Infrastructure.Authentication;
using Project.Api.Infrastructure.Http;
using Project.Api.Modules.Accounts;
using Project.Api.Modules.Accounts.Domain;

namespace Project.Api.DependencyInjection;

internal static class AuthenticationServices
{
    public static IServiceCollection AddAuthenticationAndAuthorization(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IPasswordHasher<Account>, PasswordHasher<Account>>();
        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
        {
            options.Cookie.Name = "session";
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.ExpireTimeSpan = TimeSpan.FromDays(7);   // without activity; AccountSession sets the maximum
            options.Events.OnValidatePrincipal = SessionCookie.ValidateAsync;
            options.Events.OnRedirectToLogin = context => Status(context.Response, StatusCodes.Status401Unauthorized);   // an API has no login page
            options.Events.OnRedirectToAccessDenied = context => Status(context.Response, StatusCodes.Status403Forbidden);
        });
        services.AddAntiforgery(options => options.HeaderName = Csrf.HeaderName);

        services.AddAuthorizationBuilder()   // every endpoint needs a signed-in user unless it opts out with AllowAnonymous()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        services.AddHttpContextAccessor();
        services.AddScoped<CurrentUser>();

        var attemptsPerMinute = configuration.GetValue("SignInAttemptsPerMinute", 30);
        var checksAtOnce = configuration.GetValue("PasswordChecksAtOnce", Environment.ProcessorCount);
        services.AddRateLimiter(options =>   // behind a proxy, set ASPNETCORE_FORWARDEDHEADERS_ENABLED=true or all users share one limit
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(SessionCookie.RateLimit, http => RateLimitPartition.GetFixedWindowLimiter(
                http.Connection.RemoteIpAddress, _ => new FixedWindowRateLimiterOptions { PermitLimit = attemptsPerMinute, Window = TimeSpan.FromMinutes(1) }));
            // A password check takes about 0.2 s of CPU, so a burst of sign-ins would slow every request: about one runs per core,
            // as many wait, the rest get 429. An endpoint takes one named policy, so this limit finds the sign-in endpoints by theirs.
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http =>
                http.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName == SessionCookie.RateLimit
                    ? RateLimitPartition.GetConcurrencyLimiter("password-checks", _ => new ConcurrencyLimiterOptions { PermitLimit = checksAtOnce, QueueLimit = checksAtOnce })
                    : RateLimitPartition.GetNoLimiter(""));
        });
        services.AddSingleton<SignInFailures>();
        services.AddHostedService<ExpiredSessionCleanup>();
        return services;
    }

    private static Task Status(HttpResponse response, int statusCode)
    {
        response.StatusCode = statusCode;
        return Task.CompletedTask;
    }
}

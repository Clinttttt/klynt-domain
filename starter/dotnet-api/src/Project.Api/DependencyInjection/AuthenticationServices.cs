using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Project.Api.Infrastructure.Authentication;
using Project.Api.Infrastructure.Http;
using Project.Api.Modules.Accounts.Background;
using Project.Api.Modules.Accounts.Domain;
using Project.Api.Modules.Accounts.Features.Login;
using Project.Api.Modules.Accounts.Shared;

namespace Project.Api.DependencyInjection;

internal static class AuthenticationServices
{
    public static IServiceCollection AddAuthenticationAndAuthorization(
        this IServiceCollection services, IConfiguration configuration) => services
            .AddCookieSignIn()
            .RequireSignInByDefault()
            .AddSignInLimits(configuration)
            .AddHostedService<ExpiredSessionCleanup>();

    private static IServiceCollection AddCookieSignIn(this IServiceCollection services)
    {
        services.AddSingleton<IPasswordHasher<Account>, PasswordHasher<Account>>();
        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
        {
            options.Cookie.Name = "session";
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.ExpireTimeSpan = TimeSpan.FromDays(7);
            options.Events.OnValidatePrincipal = SessionCookie.ValidateAsync;
            options.Events.OnRedirectToLogin = context => Answer(context, StatusCodes.Status401Unauthorized);
            options.Events.OnRedirectToAccessDenied = context => Answer(context, StatusCodes.Status403Forbidden);
        });
        services.AddAntiforgery(options => options.HeaderName = Csrf.HeaderName);
        services.AddHttpContextAccessor();
        return services.AddScoped<CurrentUser>();
    }

    private static IServiceCollection RequireSignInByDefault(this IServiceCollection services)
    {
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        return services;
    }

    private static IServiceCollection AddSignInLimits(this IServiceCollection services, IConfiguration configuration)
    {
        var attemptsPerMinute = configuration.GetValue("SignInAttemptsPerMinute", 30);
        var checksAtOnce = configuration.GetValue("PasswordChecksAtOnce", Environment.ProcessorCount);

        services.AddSingleton<SignInFailures>();
        return services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(SessionCookie.RateLimit, http => AttemptsPerAddress(http, attemptsPerMinute));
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
        return policy == SessionCookie.RateLimit
            ? RateLimitPartition.GetConcurrencyLimiter("password-checks", _ => new ConcurrencyLimiterOptions
            {
                PermitLimit = limit,
                QueueLimit = limit,
            })
            : RateLimitPartition.GetNoLimiter("");
    }

    private static Task Answer(RedirectContext<CookieAuthenticationOptions> context, int statusCode)
    {
        context.Response.StatusCode = statusCode;
        return Task.CompletedTask;
    }
}

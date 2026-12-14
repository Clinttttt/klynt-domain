using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Project.Api.Infrastructure.Http;
using Project.Api.Infrastructure.Persistence;

namespace Project.Api.Modules.Accounts;

// The sign-in cookie. ASP.NET Core encrypts and renews it; every request checks that its session row still exists
// and the role is unchanged, so logout and a role change take effect at once.
internal static class SessionCookie
{
    public const string RateLimit = "sign-in";
    private const string SessionIdClaim = "session_id";

    public static async Task SignInAsync(HttpContext http, Guid sessionId, AccountResponse account)
    {
        http.User = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, account.Id.ToString()),
            new Claim(ClaimTypes.Name, account.Username),
            new Claim(ClaimTypes.Role, account.Role),
            new Claim(SessionIdClaim, sessionId.ToString()),
        ], CookieAuthenticationDefaults.AuthenticationScheme));

        await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, http.User, new AuthenticationProperties { IsPersistent = true });
        Csrf.IssueToken(http);   // a CSRF token belongs to one user, so signing in needs a new one
    }

    public static Guid SessionId(ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(SessionIdClaim)!);

    public static AccountResponse Account(ClaimsPrincipal user) => new(
        Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!),
        user.FindFirstValue(ClaimTypes.Name)!,
        user.FindFirstValue(ClaimTypes.Role)!);

    public static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        var services = context.HttpContext.RequestServices;
        var id = SessionId(context.Principal!);
        var role = context.Principal!.FindFirstValue(ClaimTypes.Role);
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();

        var active = await services.GetRequiredService<AppDbContext>().AccountSessions
            .AnyAsync(s => s.Id == id && s.ExpiresAt > now && s.Account.Role == role, context.HttpContext.RequestAborted);
        if (active) return;

        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    }
}

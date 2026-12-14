using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Project.Api.Infrastructure.Http;

// Cookie sign-in needs CSRF protection: a state-changing request repeats the XSRF-TOKEN cookie in the X-XSRF-TOKEN header,
// and another site cannot read that cookie. Angular's HttpClient does this by itself.
internal static class Csrf
{
    public const string HeaderName = "X-XSRF-TOKEN";
    private const string CookieName = "XSRF-TOKEN";

    public static void IssueToken(HttpContext http)
    {
        var tokens = http.RequestServices.GetRequiredService<IAntiforgery>().GetAndStoreTokens(http);
        http.Response.Cookies.Append(CookieName, tokens.RequestToken!,
            new CookieOptions { HttpOnly = false, Secure = true, SameSite = SameSiteMode.Lax });   // the frontend's script reads it
    }

    public static IApplicationBuilder UseCsrfProtection(this IApplicationBuilder app) => app.Use(async (http, next) =>
    {
        var signedInByCookie = http.User.Identity is { IsAuthenticated: true, AuthenticationType: CookieAuthenticationDefaults.AuthenticationScheme };
        if (!signedInByCookie || await http.RequestServices.GetRequiredService<IAntiforgery>().IsRequestValidAsync(http))
        {
            await next(http);
            return;
        }

        await TypedResults.Problem(
            detail: $"The {HeaderName} header is missing or wrong.",
            statusCode: StatusCodes.Status400BadRequest,
            extensions: new Dictionary<string, object?> { ["code"] = "Csrf.TokenInvalid" }).ExecuteAsync(http);
    });
}

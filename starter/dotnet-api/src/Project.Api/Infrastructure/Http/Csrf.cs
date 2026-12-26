using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Project.Api.Infrastructure.Http;

internal static class Csrf
{
    public const string HeaderName = "X-XSRF-TOKEN";
    private const string CookieName = "XSRF-TOKEN";

    public static void IssueToken(HttpContext http)
    {
        var tokens = http.RequestServices.GetRequiredService<IAntiforgery>().GetAndStoreTokens(http);
        http.Response.Cookies.Append(CookieName, tokens.RequestToken!,
            new CookieOptions { HttpOnly = false, Secure = true, SameSite = SameSiteMode.Lax });
    }

    public static IApplicationBuilder UseCsrfProtection(this IApplicationBuilder app) => app.Use(async (http, next) =>
    {
        const string cookieSignIn = CookieAuthenticationDefaults.AuthenticationScheme;
        var signedInByCookie = http.User.Identity is { IsAuthenticated: true, AuthenticationType: cookieSignIn };
        var antiforgery = http.RequestServices.GetRequiredService<IAntiforgery>();
        if (!signedInByCookie || await antiforgery.IsRequestValidAsync(http))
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

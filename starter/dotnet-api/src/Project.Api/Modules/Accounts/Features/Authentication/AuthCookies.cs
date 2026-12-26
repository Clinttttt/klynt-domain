using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.JsonWebTokens;
using Project.Api.Common.Auth;

namespace Project.Api.Modules.Accounts.Features.Authentication;

internal static class AuthCookies
{
    private const string RefreshTokenName = "refresh_token";

    private static readonly CookieOptions AccessTokenOptions =
        new() { HttpOnly = true, Secure = true, SameSite = SameSiteMode.Lax };

    private static readonly CookieOptions RefreshTokenOptions =
        new(AccessTokenOptions) { Path = "/api/auth" };

    public static void SignIn(HttpContext http, LoginResult login)
    {
        http.Response.Cookies.Append(JwtAuthentication.CookieName, login.AccessToken, AccessTokenOptions);
        http.Response.Cookies.Append(RefreshTokenName, login.RefreshToken,
            new CookieOptions(RefreshTokenOptions) { MaxAge = Domain.Accounts.RefreshToken.Lifetime });

        var claims = new JsonWebToken(login.AccessToken).Claims;
        http.User = new ClaimsPrincipal(new ClaimsIdentity(claims, JwtBearerDefaults.AuthenticationScheme));
        Csrf.IssueToken(http);
    }

    public static string RefreshToken(HttpContext http) => http.Request.Cookies[RefreshTokenName] ?? "";

    public static void SignOut(HttpContext http)
    {
        http.Response.Cookies.Delete(JwtAuthentication.CookieName, AccessTokenOptions);
        http.Response.Cookies.Delete(RefreshTokenName, RefreshTokenOptions);
    }
}

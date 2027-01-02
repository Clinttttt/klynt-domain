using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Project.Common.Auth;

public static class AuthCookies
{
    public const string AccessToken = "access_token";
    public const string RefreshToken = "refresh_token";

    private static readonly CookieOptions AccessTokenOptions =
        new() { HttpOnly = true, Secure = true, SameSite = SameSiteMode.Lax };

    private static readonly CookieOptions RefreshTokenOptions = new(AccessTokenOptions) { Path = "/api/users" };

    public static void SetAuthCookies(this HttpContext http, string accessToken, string refreshToken)
    {
        http.Response.Cookies.Append(AccessToken, accessToken, AccessTokenOptions);
        http.Response.Cookies.Append(RefreshToken, refreshToken, new CookieOptions(RefreshTokenOptions)
        {
            MaxAge = TimeSpan.FromDays(JwtOptions.RefreshTokenExpirationInDays),
        });

        IEnumerable<Claim> claims = new JsonWebToken(accessToken).Claims;
        http.User = new ClaimsPrincipal(new ClaimsIdentity(claims, JwtBearerDefaults.AuthenticationScheme));
        Csrf.IssueToken(http);
    }

    public static string GetRefreshToken(this HttpContext http) => http.Request.Cookies[RefreshToken] ?? "";

    public static void DeleteAuthCookies(this HttpContext http)
    {
        http.Response.Cookies.Delete(AccessToken, AccessTokenOptions);
        http.Response.Cookies.Delete(RefreshToken, RefreshTokenOptions);
    }
}

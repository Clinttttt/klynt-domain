// Issues a short-lived access token (JWT with the user id, role and permission claims) and a refresh token that the
// database stores only as a hash. Copy into Features/Authentication/. Package: Microsoft.AspNetCore.Authentication.JwtBearer.
// Settings: section "Jwt" in user-secrets or a secret store; SigningKey is at least 32 random bytes.
// Register: builder.Services.AddOptions<JwtOptions>().BindConfiguration("Jwt").ValidateDataAnnotations().ValidateOnStart();
//           builder.Services.AddScoped<TokenService>();
// AddJwtBearer validates with the same Issuer, Audience and SigningKey.
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Project.Api.Infrastructure.Authentication;

namespace Project.Api.Features.Authentication;

public sealed class JwtOptions
{
    [Required] public string Issuer { get; init; } = "";
    [Required] public string Audience { get; init; } = "";
    [Required, MinLength(32)] public string SigningKey { get; init; } = "";
    public TimeSpan AccessTokenLifetime { get; init; } = TimeSpan.FromMinutes(15);
    public TimeSpan RefreshTokenLifetime { get; init; } = TimeSpan.FromDays(7);
}

public sealed record TokenResponse(string AccessToken, string RefreshToken);

internal sealed class TokenService(IOptions<JwtOptions> options, TimeProvider clock)
{
    private readonly JwtOptions jwt = options.Value;

    public string CreateAccessToken(Guid userId, string role)
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, userId.ToString()), new(ClaimTypes.Role, role) };
        claims.AddRange(RolePermissions.For(role).Select(permission => new Claim(CustomClaimTypes.Permission, permission)));

        var now = clock.GetUtcNow().UtcDateTime;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = jwt.Issuer,
            Audience = jwt.Audience,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = now,
            NotBefore = now,
            Expires = now + jwt.AccessTokenLifetime,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)), SecurityAlgorithms.HmacSha256),
        });
    }

    // The client gets Token once; the database stores Hash and ExpiresAt. Rotate on every refresh: revoke the old row.
    public (string Token, string Hash, DateTimeOffset ExpiresAt) CreateRefreshToken()
    {
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        return (token, Hash(token), clock.GetUtcNow() + jwt.RefreshTokenLifetime);
    }

    public static string Hash(string refreshToken) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken)));
}

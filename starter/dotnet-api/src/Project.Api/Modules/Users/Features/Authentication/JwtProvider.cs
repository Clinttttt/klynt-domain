using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Project.Api.Modules.Users.Domain.Users;
using Project.Common.Auth;

namespace Project.Api.Modules.Users.Features.Authentication;

internal sealed class JwtProvider(IOptions<JwtOptions> options, TimeProvider timeProvider)
{
    private readonly JwtOptions jwt = options.Value;

    public string CreateToken(User user)
    {
        SymmetricSecurityKey key = new(Encoding.UTF8.GetBytes(jwt.SecretKey));
        DateTime now = timeProvider.GetUtcNow().UtcDateTime;

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = jwt.Issuer,
            Audience = jwt.Audience,
            Subject = new ClaimsIdentity(
            [
                new Claim("sub", user.Id.ToString()),
                new Claim("name", user.Username),
                new Claim("role", user.Role),
            ]),
            IssuedAt = now,
            NotBefore = now,
            Expires = now.AddMinutes(jwt.ExpirationInMinutes),
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha512),
        });
    }

    public static string CreateRefreshToken() => RandomNumberGenerator.GetHexString(64);
}

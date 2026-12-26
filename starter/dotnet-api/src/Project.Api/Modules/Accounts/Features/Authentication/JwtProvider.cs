using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Project.Api.Common.Auth;
using Project.Api.Modules.Accounts.Domain.Accounts;

namespace Project.Api.Modules.Accounts.Features.Authentication;

internal sealed class JwtProvider(IOptions<JwtOptions> options, TimeProvider clock)
{
    private readonly JwtOptions jwt = options.Value;

    public string CreateToken(Account account)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SecretKey));
        var now = clock.GetUtcNow().UtcDateTime;

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = jwt.Issuer,
            Audience = jwt.Audience,
            Subject = new ClaimsIdentity(
            [
                new Claim("sub", account.Id.ToString()),
                new Claim("name", account.Username),
                new Claim("role", account.Role),
            ]),
            IssuedAt = now,
            NotBefore = now,
            Expires = now.AddMinutes(jwt.ExpirationInMinutes),
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha512),
        });
    }

    public static string CreateRefreshToken() => RandomNumberGenerator.GetHexString(64);
}

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Project.Api.Modules.Users.Database;
using Project.Api.Modules.Users.Domain.Users;
using Project.Common.Auth;
using Project.Common.Domain;
using Project.Common.Web;

namespace Project.Api.Modules.Users.Features.Authentication;

internal sealed record RefreshTokenCommand(string RefreshToken);

internal sealed class RefreshTokenCommandHandler(UsersDbContext db, JwtProvider jwtProvider, TimeProvider timeProvider)
{
    public async Task<Result<AuthTokenResponse>> Handle(
        RefreshTokenCommand command, CancellationToken cancellationToken)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        string hash = RefreshToken.Hash(command.RefreshToken);
        RefreshToken? refreshToken = await db.RefreshTokens
            .Include(r => r.User)
            .SingleOrDefaultAsync(r => r.TokenHash == hash && r.ExpiresAt > now, cancellationToken);
        if (refreshToken is null)
        {
            return UserErrors.InvalidRefreshToken;
        }

        string newToken = JwtProvider.CreateRefreshToken();
        refreshToken.ReplaceWith(newToken, now.AddDays(JwtOptions.RefreshTokenExpirationInDays));
        await db.SaveChangesAsync(cancellationToken);

        return new AuthTokenResponse(jwtProvider.CreateToken(refreshToken.User), newToken);
    }
}

internal sealed class RefreshTokenEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/users/refresh", RefreshAsync).AllowAnonymous();

    private static async Task<Results<NoContent, ApiProblem>> RefreshAsync(
        RefreshTokenCommandHandler handler, HttpContext http, CancellationToken cancellationToken)
    {
        Result<AuthTokenResponse> result = await handler.Handle(
            new RefreshTokenCommand(http.GetRefreshToken()), cancellationToken);
        if (!result.IsSuccess)
        {
            return new ApiProblem(result.Error!);
        }

        http.SetAuthCookies(result.Value!.AccessToken, result.Value.RefreshToken);
        return TypedResults.NoContent();
    }
}

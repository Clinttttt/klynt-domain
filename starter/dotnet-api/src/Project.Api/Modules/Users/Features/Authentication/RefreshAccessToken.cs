using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Project.Api.Common.Auth;
using Project.Api.Common.Database;
using Project.Api.Common.Domain;
using Project.Api.Common.Web;
using Project.Api.Modules.Users.Domain.Users;

namespace Project.Api.Modules.Users.Features.Authentication;

internal sealed record RefreshAccessTokenCommand(string RefreshToken);

internal sealed class RefreshAccessTokenHandler(AppDbContext db, JwtProvider jwtProvider, TimeProvider clock)
{
    public async Task<Result<AuthTokenResponse>> Handle(RefreshAccessTokenCommand command, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var hash = RefreshToken.Hash(command.RefreshToken);
        var refreshToken = await db.RefreshTokens
            .Include(r => r.User)
            .SingleOrDefaultAsync(r => r.TokenHash == hash && r.ExpiresAt > now, ct);
        if (refreshToken is null) return UserErrors.InvalidRefreshToken;

        var newToken = JwtProvider.CreateRefreshToken();
        refreshToken.ReplaceWith(newToken, now.AddDays(JwtOptions.RefreshTokenExpirationInDays));
        await db.SaveChangesAsync(ct);

        return new AuthTokenResponse(jwtProvider.CreateToken(refreshToken.User), newToken);
    }
}

internal sealed class RefreshAccessTokenEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/users/refresh", RefreshAsync).AllowAnonymous();

    private static async Task<Results<NoContent, ApiProblem>> RefreshAsync(
        RefreshAccessTokenHandler handler, HttpContext http, CancellationToken ct)
    {
        var result = await handler.Handle(new RefreshAccessTokenCommand(http.GetRefreshToken()), ct);
        if (!result.IsSuccess) return new ApiProblem(result.Error!);

        http.SetAuthCookies(result.Value!.AccessToken, result.Value.RefreshToken);
        return TypedResults.NoContent();
    }
}

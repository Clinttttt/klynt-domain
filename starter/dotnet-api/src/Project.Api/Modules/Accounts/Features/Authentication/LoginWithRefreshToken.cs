using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Project.Api.Common.Database;
using Project.Api.Common.Domain;
using Project.Api.Common.Web;
using Project.Api.Modules.Accounts.Domain.Accounts;

namespace Project.Api.Modules.Accounts.Features.Authentication;

internal sealed record LoginWithRefreshTokenCommand(string RefreshToken);

internal sealed class LoginWithRefreshTokenHandler(AppDbContext db, JwtProvider jwtProvider, TimeProvider clock)
{
    public async Task<Result<LoginResult>> Handle(LoginWithRefreshTokenCommand command, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var hash = RefreshToken.Hash(command.RefreshToken);
        var refreshToken = await db.RefreshTokens
            .Include(r => r.Account)
            .SingleOrDefaultAsync(r => r.TokenHash == hash && r.ExpiresAt > now, ct);
        if (refreshToken is null) return AccountErrors.InvalidRefreshToken;

        var newToken = JwtProvider.CreateRefreshToken();
        refreshToken.ReplaceWith(newToken, now);
        await db.SaveChangesAsync(ct);

        var account = refreshToken.Account;
        return new LoginResult(jwtProvider.CreateToken(account), newToken, AccountResponse.From(account));
    }
}

internal sealed class LoginWithRefreshTokenEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/auth/refresh", RefreshAsync).AllowAnonymous();

    private static async Task<Results<Ok<AccountResponse>, ApiProblem>> RefreshAsync(
        LoginWithRefreshTokenHandler handler, HttpContext http, CancellationToken ct)
    {
        var result = await handler.Handle(new LoginWithRefreshTokenCommand(AuthCookies.RefreshToken(http)), ct);
        if (!result.IsSuccess) return new ApiProblem(result.Error!);

        AuthCookies.SignIn(http, result.Value!);
        return TypedResults.Ok(result.Value!.Account);
    }
}

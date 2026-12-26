using Microsoft.EntityFrameworkCore;
using Project.Api.Common.Database;
using Project.Api.Common.Domain;
using Project.Api.Common.Web;
using Project.Api.Modules.Accounts.Domain.Accounts;

namespace Project.Api.Modules.Accounts.Features.Authentication;

internal sealed record LogoutCommand(string RefreshToken);

internal sealed class LogoutHandler(AppDbContext db)
{
    public async Task<Result> Handle(LogoutCommand command, CancellationToken ct)
    {
        var hash = RefreshToken.Hash(command.RefreshToken);
        await db.RefreshTokens.Where(r => r.TokenHash == hash).ExecuteDeleteAsync(ct);
        return Result.Success();
    }
}

internal sealed class LogoutEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/auth/logout", async (LogoutHandler handler, HttpContext http, CancellationToken ct) =>
        {
            var result = await handler.Handle(new LogoutCommand(AuthCookies.RefreshToken(http)), ct);
            AuthCookies.SignOut(http);
            return result.ToHttpResult();
        }).AllowAnonymous();
}

using Microsoft.EntityFrameworkCore;
using Project.Api.Common.Auth;
using Project.Api.Common.Database;
using Project.Api.Common.Domain;
using Project.Api.Common.Web;
using Project.Api.Modules.Users.Domain.Users;

namespace Project.Api.Modules.Users.Features.Authentication;

internal sealed record LogoutUserCommand(string RefreshToken);

internal sealed class LogoutUserCommandHandler(AppDbContext db)
{
    public async Task<Result> Handle(LogoutUserCommand command, CancellationToken ct)
    {
        var hash = RefreshToken.Hash(command.RefreshToken);
        await db.RefreshTokens.Where(r => r.TokenHash == hash).ExecuteDeleteAsync(ct);
        return Result.Success();
    }
}

internal sealed class LogoutUserEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/users/logout",
            async (LogoutUserCommandHandler handler, HttpContext http, CancellationToken ct) =>
            {
                var result = await handler.Handle(new LogoutUserCommand(http.GetRefreshToken()), ct);
                http.DeleteAuthCookies();
                return result.ToHttpResult();
            }).AllowAnonymous();
}

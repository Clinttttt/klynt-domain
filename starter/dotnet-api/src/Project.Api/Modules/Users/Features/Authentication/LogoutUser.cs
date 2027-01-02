using Microsoft.EntityFrameworkCore;
using Project.Api.Modules.Users.Database;
using Project.Api.Modules.Users.Domain.Users;
using Project.Common.Auth;
using Project.Common.Domain;
using Project.Common.Web;

namespace Project.Api.Modules.Users.Features.Authentication;

internal sealed record LogoutUserCommand(string RefreshToken);

internal sealed class LogoutUserCommandHandler(UsersDbContext db)
{
    public async Task<Result> Handle(LogoutUserCommand command, CancellationToken cancellationToken)
    {
        string hash = RefreshToken.Hash(command.RefreshToken);
        await db.RefreshTokens.Where(r => r.TokenHash == hash).ExecuteDeleteAsync(cancellationToken);
        return Result.Success();
    }
}

internal sealed class LogoutUserEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/users/logout",
            async (LogoutUserCommandHandler handler, HttpContext http, CancellationToken cancellationToken) =>
            {
                Result result = await handler.Handle(new LogoutUserCommand(http.GetRefreshToken()), cancellationToken);
                http.DeleteAuthCookies();
                return result.ToHttpResult();
            }).AllowAnonymous();
}

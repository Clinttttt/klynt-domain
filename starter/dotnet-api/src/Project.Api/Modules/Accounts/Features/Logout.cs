using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Project.Api.Abstractions;
using Project.Api.Domain.Common;
using Project.Api.Infrastructure.Http;
using Project.Api.Infrastructure.Persistence;
using Project.Api.Modules.Accounts.Shared;

namespace Project.Api.Modules.Accounts.Features.Logout;

internal sealed record Command(Guid SessionId);

internal sealed class Handler(AppDbContext db)
{
    public async Task<Result> Handle(Command command, CancellationToken ct)
    {
        await db.AccountSessions.Where(s => s.Id == command.SessionId).ExecuteDeleteAsync(ct);
        return Result.Success();
    }
}

internal sealed class Endpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/auth/logout", async (Handler handler, HttpContext http, CancellationToken ct) =>
        {
            var result = await handler.Handle(new Command(SessionCookie.SessionId(http.User)), ct);
            await http.SignOutAsync();
            return result.ToHttpResult();
        });
}

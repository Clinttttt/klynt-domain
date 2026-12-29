using Microsoft.EntityFrameworkCore;
using Project.Api.Common.Auth;
using Project.Api.Common.Database;
using Project.Api.Common.Domain;
using Project.Api.Common.Web;
using Project.Api.Modules.Users.Domain.Users;

namespace Project.Api.Modules.Users.Features.Users;

internal sealed record UserResponse(Guid Id, string Username, string Role);

internal sealed class GetCurrentUserQueryHandler(AppDbContext db, CurrentUser currentUser)
{
    public async Task<Result<UserResponse>> Handle(CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking()
            .Where(u => u.Id == currentUser.Id)
            .Select(u => new UserResponse(u.Id, u.Username, u.Role))
            .SingleOrDefaultAsync(ct);

        return user is null ? UserErrors.NotFound(currentUser.Id) : user;
    }
}

internal sealed class GetCurrentUserEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/users/me", async (GetCurrentUserQueryHandler handler, CancellationToken ct) =>
            (await handler.Handle(ct)).ToHttpResult());
}

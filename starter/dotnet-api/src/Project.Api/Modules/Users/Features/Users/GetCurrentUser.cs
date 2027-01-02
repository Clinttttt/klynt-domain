using Microsoft.EntityFrameworkCore;
using Project.Api.Modules.Users.Database;
using Project.Api.Modules.Users.Domain.Users;
using Project.Common.Auth;
using Project.Common.Domain;
using Project.Common.Web;

namespace Project.Api.Modules.Users.Features.Users;

internal sealed record UserResponse(Guid Id, string Username, string Role);

internal sealed class GetCurrentUserQueryHandler(UsersDbContext db, CurrentUser currentUser)
{
    public async Task<Result<UserResponse>> Handle(CancellationToken cancellationToken)
    {
        UserResponse? user = await db.Users.AsNoTracking()
            .Where(u => u.Id == currentUser.Id)
            .Select(u => new UserResponse(u.Id, u.Username, u.Role))
            .SingleOrDefaultAsync(cancellationToken);

        return user is null ? UserErrors.NotFound(currentUser.Id) : user;
    }
}

internal sealed class GetCurrentUserEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/users/me", async (GetCurrentUserQueryHandler handler, CancellationToken cancellationToken) =>
            (await handler.Handle(cancellationToken)).ToHttpResult());
}

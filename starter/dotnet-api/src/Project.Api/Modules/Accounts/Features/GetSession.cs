using Project.Api.Abstractions;
using Project.Api.Infrastructure.Http;
using Project.Api.Modules.Accounts.Shared;

namespace Project.Api.Modules.Accounts.Features.GetSession;

internal sealed class Endpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/auth/session", (HttpContext http) =>
        {
            Csrf.IssueToken(http);
            return TypedResults.Ok(SessionCookie.Account(http.User));
        });
}

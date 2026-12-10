using Project.Api.Abstractions;
using Project.Api.Infrastructure.Http;

namespace Project.Api.Modules.Accounts.Features.GetSession;

// The frontend calls this when it starts: who is signed in (401 when nobody is), plus a fresh CSRF token.
internal sealed class Endpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/auth/session", (HttpContext http) =>
        {
            Csrf.IssueToken(http);
            return TypedResults.Ok(SessionCookie.Account(http.User));
        });
}

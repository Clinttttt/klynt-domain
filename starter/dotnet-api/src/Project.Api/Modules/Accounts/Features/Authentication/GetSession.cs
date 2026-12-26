using Project.Api.Common.Auth;
using Project.Api.Common.Web;

namespace Project.Api.Modules.Accounts.Features.Authentication;

internal sealed class GetSessionEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/auth/session", (HttpContext http) =>
        {
            Csrf.IssueToken(http);
            return TypedResults.Ok(AccountResponse.From(http.User));
        });
}

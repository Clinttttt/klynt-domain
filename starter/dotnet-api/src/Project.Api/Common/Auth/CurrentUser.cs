using System.Security.Claims;

namespace Project.Api.Common.Auth;

internal sealed class CurrentUser(IHttpContextAccessor accessor)
{
    public Guid Id =>
        Guid.TryParse(accessor.HttpContext?.User.FindFirstValue("sub"), out var id)
            ? id
            : throw new InvalidOperationException("The request has no signed-in user.");
}

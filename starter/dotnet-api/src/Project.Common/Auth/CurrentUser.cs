using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace Project.Common.Auth;

public sealed class CurrentUser(IHttpContextAccessor accessor)
{
    public Guid Id =>
        Guid.TryParse(accessor.HttpContext?.User.FindFirstValue("sub"), out Guid id)
            ? id
            : throw new InvalidOperationException("The request has no signed-in user.");
}

using Microsoft.AspNetCore.Authorization;
using Project.Api.Infrastructure.Authentication;

namespace Project.Api.DependencyInjection;

internal static class AuthenticationServices
{
    // Tokens come from the identity provider set under Authentication:Schemes:Bearer.
    // Local development: dotnet user-jwts create. Self-issued tokens: Klynt's TokenService template.
    public static IServiceCollection AddAuthenticationAndAuthorization(this IServiceCollection services)
    {
        services.AddAuthentication().AddJwtBearer();
        services.AddAuthorizationBuilder()   // every endpoint needs a signed-in user unless it opts out with AllowAnonymous()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        services.AddHttpContextAccessor();
        services.AddScoped<CurrentUser>();
        return services;
    }
}

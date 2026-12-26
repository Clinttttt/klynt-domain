using Microsoft.AspNetCore.Identity;
using Project.Api.Common.Web;
using Project.Api.Modules.Users.Domain.Users;
using Project.Api.Modules.Users.Features.Authentication;

namespace Project.Api.Modules.Users;

internal static class UsersModule
{
    public static IServiceCollection AddUsersModule(this IServiceCollection services)
    {
        services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
        services.AddSingleton<JwtProvider>();
        return services.AddUseCases(typeof(UsersModule));
    }

    public static IEndpointRouteBuilder MapUsersEndpoints(this IEndpointRouteBuilder app) =>
        app.MapEndpoints(typeof(UsersModule));
}

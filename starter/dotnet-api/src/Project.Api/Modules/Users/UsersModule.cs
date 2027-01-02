using Microsoft.AspNetCore.Identity;
using Project.Api.Modules.Users.Database;
using Project.Api.Modules.Users.Domain.Users;
using Project.Api.Modules.Users.Features.Authentication;
using Project.Common.Database;
using Project.Common.Web;

namespace Project.Api.Modules.Users;

internal static class UsersModule
{
    public static IServiceCollection AddUsersModule(this IServiceCollection services) =>
        services
            .AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>()
            .AddSingleton<JwtProvider>()
            .AddModuleDatabase<UsersDbContext>(Schemas.Users)
            .AddUseCases(typeof(UsersModule));

    public static IEndpointRouteBuilder MapUsersEndpoints(this IEndpointRouteBuilder app) =>
        app.MapEndpoints(typeof(UsersModule));
}

using Microsoft.AspNetCore.Identity;
using Project.Api.Common.Web;
using Project.Api.Modules.Accounts.Domain.Accounts;
using Project.Api.Modules.Accounts.Features.Authentication;

namespace Project.Api.Modules.Accounts;

internal static class AccountsModule
{
    public static IServiceCollection AddAccountsModule(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.AddUseCases(typeof(AccountsModule));
        services.AddSingleton<IPasswordHasher<Account>, PasswordHasher<Account>>();
        services.AddSingleton<JwtProvider>();
        return services.AddSignInLimits(configuration);
    }

    public static IEndpointRouteBuilder MapAccountsEndpoints(this IEndpointRouteBuilder app) =>
        app.MapEndpoints(typeof(AccountsModule));
}

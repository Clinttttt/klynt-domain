using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Project.Api.Common.Database;
using Project.Api.Common.Domain;
using Project.Api.Common.Web;
using Project.Api.Modules.Accounts.Domain.Accounts;

namespace Project.Api.Modules.Accounts.Features.Authentication;

internal sealed record LoginCommand(string Username, string Password);

internal sealed class LoginValidator : AbstractValidator<LoginCommand>
{
    public LoginValidator()
    {
        RuleFor(command => command.Username).NotEmpty().MaximumLength(Account.UsernameMaxLength);
        RuleFor(command => command.Password).NotEmpty().MaximumLength(Account.PasswordMaxLength);
    }
}

internal sealed class LoginHandler(
    AppDbContext db,
    IPasswordHasher<Account> passwords,
    SignInFailures failures,
    JwtProvider jwtProvider,
    TimeProvider clock)
{
    private static readonly string SameDurationHashForUnknownUsernames =
        new PasswordHasher<Account>().HashPassword(null!, Guid.NewGuid().ToString());

    public async Task<Result<LoginResult>> Handle(LoginCommand command, CancellationToken ct)
    {
        var username = Account.Normalize(command.Username);
        if (failures.TooMany(username)) return AccountErrors.TooManyFailedSignIns;

        var account = await db.Accounts.SingleOrDefaultAsync(a => a.Username == username, ct);
        var hash = account?.PasswordHash ?? SameDurationHashForUnknownUsernames;
        var check = passwords.VerifyHashedPassword(account!, hash, command.Password);
        if (account is null || check == PasswordVerificationResult.Failed)
        {
            failures.Add(username);
            return AccountErrors.InvalidCredentials;
        }

        if (check == PasswordVerificationResult.SuccessRehashNeeded)
            account.ChangePasswordHash(passwords.HashPassword(account, command.Password));

        var now = clock.GetUtcNow();
        await db.RefreshTokens.Where(r => r.AccountId == account.Id && r.ExpiresAt <= now).ExecuteDeleteAsync(ct);
        var refreshToken = JwtProvider.CreateRefreshToken();
        db.RefreshTokens.Add(RefreshToken.Create(account.Id, refreshToken, now));
        await db.SaveChangesAsync(ct);

        return new LoginResult(jwtProvider.CreateToken(account), refreshToken, AccountResponse.From(account));
    }
}

internal sealed class LoginEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/auth/login", SignInAsync)
           .AllowAnonymous()
           .AddEndpointFilter<ValidationFilter<LoginCommand>>()
           .RequireRateLimiting(SignInLimits.Policy);

    private static async Task<Results<Ok<AccountResponse>, ApiProblem>> SignInAsync(
        LoginCommand command, LoginHandler handler, HttpContext http, CancellationToken ct)
    {
        var result = await handler.Handle(command, ct);
        if (!result.IsSuccess) return new ApiProblem(result.Error!);

        AuthCookies.SignIn(http, result.Value!);
        return TypedResults.Ok(result.Value!.Account);
    }
}

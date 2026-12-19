using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Project.Api.Abstractions;
using Project.Api.Domain.Common;
using Project.Api.Infrastructure.Http;
using Project.Api.Infrastructure.Persistence;
using Project.Api.Modules.Accounts.Domain;

namespace Project.Api.Modules.Accounts.Features.Login;

internal sealed record Command(string Username, string Password);

internal sealed record Session(Guid Id, AccountResponse Account);

internal sealed class Validator : AbstractValidator<Command>
{
    public Validator()
    {
        RuleFor(command => command.Username).NotEmpty().MaximumLength(Account.UsernameMaxLength);
        RuleFor(command => command.Password).NotEmpty().MaximumLength(Account.PasswordMaxLength);
    }
}

internal sealed class Handler(AppDbContext db, IPasswordHasher<Account> passwords, SignInFailures failures, TimeProvider clock)
{
    // An unknown username is checked against this hash, so it takes as long as a wrong password.
    private static readonly string UnknownAccountHash = new PasswordHasher<Account>().HashPassword(null!, Guid.NewGuid().ToString());

    public async Task<Result<Session>> Handle(Command command, CancellationToken ct)
    {
        var username = Account.Normalize(command.Username);
        if (failures.TooMany(username)) return AccountErrors.TooManyFailedSignIns;   // before the costly password check

        var account = await db.Accounts.SingleOrDefaultAsync(a => a.Username == username, ct);
        var check = passwords.VerifyHashedPassword(account!, account?.PasswordHash ?? UnknownAccountHash, command.Password);
        if (account is null || check == PasswordVerificationResult.Failed)
        {
            failures.Add(username);
            return AccountErrors.InvalidCredentials;
        }

        if (check == PasswordVerificationResult.SuccessRehashNeeded)
            account.ChangePasswordHash(passwords.HashPassword(account, command.Password));

        var session = AccountSession.Start(account.Id, clock.GetUtcNow());
        db.AccountSessions.Add(session);
        await db.SaveChangesAsync(ct);
        return new Session(session.Id, AccountResponse.From(account));
    }
}

internal sealed class Endpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/auth/login", async Task<Results<Ok<AccountResponse>, ApiProblem>> (Command command, Handler handler, HttpContext http, CancellationToken ct) =>
            {
                var result = await handler.Handle(command, ct);
                if (!result.IsSuccess) return new ApiProblem(result.Error!);

                await SessionCookie.SignInAsync(http, result.Value!.Id, result.Value.Account);
                return TypedResults.Ok(result.Value.Account);
            })
           .AllowAnonymous()
           .AddEndpointFilter<ValidationFilter<Command>>()
           .RequireRateLimiting(SessionCookie.RateLimit);
}

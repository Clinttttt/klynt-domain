using System.Threading.RateLimiting;
using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Project.Api.Abstractions;
using Project.Api.Domain.Common;
using Project.Api.Infrastructure.Http;
using Project.Api.Infrastructure.Persistence;
using Project.Api.Modules.Accounts.Domain;
using Project.Api.Modules.Accounts.Shared;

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

internal sealed class Handler(
    AppDbContext db,
    IPasswordHasher<Account> passwords,
    SignInFailures failures,
    TimeProvider clock)
{
    private static readonly string SameDurationHashForUnknownUsernames =
        new PasswordHasher<Account>().HashPassword(null!, Guid.NewGuid().ToString());

    public async Task<Result<Session>> Handle(Command command, CancellationToken ct)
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

        var session = AccountSession.Start(account.Id, clock.GetUtcNow());
        db.AccountSessions.Add(session);
        await db.SaveChangesAsync(ct);
        return new Session(session.Id, AccountResponse.From(account));
    }
}

internal sealed class SignInFailures : IDisposable
{
    private readonly PartitionedRateLimiter<string> failures = PartitionedRateLimiter.Create<string, string>(username =>
        RateLimitPartition.GetFixedWindowLimiter(username, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromMinutes(15),
        }));

    public bool TooMany(string username)
    {
        using var check = failures.AttemptAcquire(username, permitCount: 0);
        return !check.IsAcquired;
    }

    public void Add(string username) => failures.AttemptAcquire(username).Dispose();

    public void Dispose() => failures.Dispose();
}

internal sealed class Endpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/auth/login", SignInAsync)
           .AllowAnonymous()
           .AddEndpointFilter<ValidationFilter<Command>>()
           .RequireRateLimiting(SessionCookie.RateLimit);

    private static async Task<Results<Ok<AccountResponse>, ApiProblem>> SignInAsync(
        Command command, Handler handler, HttpContext http, CancellationToken ct)
    {
        var result = await handler.Handle(command, ct);
        if (!result.IsSuccess) return new ApiProblem(result.Error!);

        await SessionCookie.SignInAsync(http, result.Value!.Id, result.Value.Account);
        return TypedResults.Ok(result.Value.Account);
    }
}

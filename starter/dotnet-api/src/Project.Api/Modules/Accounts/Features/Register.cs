using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Project.Api.Abstractions;
using Project.Api.Domain.Common;
using Project.Api.Infrastructure.Http;
using Project.Api.Infrastructure.Persistence;
using Project.Api.Modules.Accounts.Domain;
using Project.Api.Modules.Accounts.Shared;

namespace Project.Api.Modules.Accounts.Features.Register;

internal sealed record Command(string Username, string Password);

internal sealed class Validator : AbstractValidator<Command>
{
    public Validator()
    {
        RuleFor(command => command.Username).Cascade(CascadeMode.Stop)
            .NotEmpty().Length(Account.UsernameMinLength, Account.UsernameMaxLength).Matches(@"\A[a-zA-Z0-9_]+\z");
        RuleFor(command => command.Password).NotEmpty().Length(Account.PasswordMinLength, Account.PasswordMaxLength);
    }
}

internal sealed class Handler(AppDbContext db, IPasswordHasher<Account> passwords)
{
    public async Task<Result<AccountResponse>> Handle(Command command, CancellationToken ct)
    {
        var account = Account.Register(command.Username, passwords.HashPassword(null!, command.Password));
        db.Accounts.Add(account);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return AccountErrors.UsernameTaken;
        }

        return AccountResponse.From(account);
    }
}

internal sealed class Endpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/auth/register",
                async (Command command, Handler handler, CancellationToken ct) =>
                    (await handler.Handle(command, ct)).ToCreated(_ => "/api/auth/session"))
           .AllowAnonymous()
           .AddEndpointFilter<ValidationFilter<Command>>()
           .RequireRateLimiting(SessionCookie.RateLimit);
}

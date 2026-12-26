using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Project.Api.Common.Database;
using Project.Api.Common.Domain;
using Project.Api.Common.Web;
using Project.Api.Modules.Accounts.Domain.Accounts;

namespace Project.Api.Modules.Accounts.Features.Authentication;

internal sealed record RegisterAccountCommand(string Username, string Password);

internal sealed class RegisterAccountValidator : AbstractValidator<RegisterAccountCommand>
{
    public RegisterAccountValidator()
    {
        RuleFor(command => command.Username).Cascade(CascadeMode.Stop)
            .NotEmpty().Length(Account.UsernameMinLength, Account.UsernameMaxLength).Matches(@"\A[a-zA-Z0-9_]+\z");
        RuleFor(command => command.Password).NotEmpty().Length(Account.PasswordMinLength, Account.PasswordMaxLength);
    }
}

internal sealed class RegisterAccountHandler(AppDbContext db, IPasswordHasher<Account> passwords)
{
    public async Task<Result<AccountResponse>> Handle(RegisterAccountCommand command, CancellationToken ct)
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

internal sealed class RegisterAccountEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/auth/register",
                async (RegisterAccountCommand command, RegisterAccountHandler handler, CancellationToken ct) =>
                    (await handler.Handle(command, ct)).ToCreated(_ => "/api/auth/session"))
           .AllowAnonymous()
           .AddEndpointFilter<ValidationFilter<RegisterAccountCommand>>()
           .RequireRateLimiting(SignInLimits.Policy);
}

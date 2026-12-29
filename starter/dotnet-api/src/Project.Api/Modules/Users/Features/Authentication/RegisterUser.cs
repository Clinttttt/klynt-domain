using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Project.Api.Common;
using Project.Api.Common.Database;
using Project.Api.Common.Domain;
using Project.Api.Common.Web;
using Project.Api.Modules.Users.Domain.Users;

namespace Project.Api.Modules.Users.Features.Authentication;

internal sealed record RegisterUserCommand(string Username, string Password);

internal sealed record RegisterUserResponse(Guid Id);

internal sealed class RegisterUserCommandValidator : AbstractValidator<RegisterUserCommand>
{
    public RegisterUserCommandValidator()
    {
        RuleFor(command => command.Username)
            .NotEmpty().Length(User.UsernameMinLength, User.UsernameMaxLength).Matches(@"\A[a-zA-Z0-9_]+\z");
        RuleFor(command => command.Password).NotEmpty().Length(User.PasswordMinLength, User.PasswordMaxLength);
    }
}

internal sealed class RegisterUserCommandHandler(
    AppDbContext db, IPasswordHasher<User> passwords, IValidator<RegisterUserCommand> validator)
{
    public async Task<Result<RegisterUserResponse>> Handle(RegisterUserCommand command, CancellationToken ct)
    {
        if (await validator.ValidateToErrorAsync(command, ct) is Error validationError) return validationError;

        var user = User.Register(command.Username, passwords.HashPassword(null!, command.Password));
        db.Users.Add(user);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return UserErrors.UsernameTaken;
        }

        return new RegisterUserResponse(user.Id);
    }
}

internal sealed class RegisterUserEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/users/register",
                async (RegisterUserCommand command, RegisterUserCommandHandler handler, CancellationToken ct) =>
                    (await handler.Handle(command, ct)).ToCreated(_ => "/api/users/me"))
           .AllowAnonymous()
           .RequireRateLimiting(RateLimiting.AuthPolicy);
}

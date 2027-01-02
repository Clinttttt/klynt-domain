using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Project.Api.Modules.Users.Database;
using Project.Api.Modules.Users.Domain.Users;
using Project.Common;
using Project.Common.Domain;
using Project.Common.Web;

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
    UsersDbContext db, IPasswordHasher<User> passwordHasher, IValidator<RegisterUserCommand> validator)
{
    public async Task<Result<RegisterUserResponse>> Handle(
        RegisterUserCommand command, CancellationToken cancellationToken)
    {
        if (await validator.ValidateToErrorAsync(command, cancellationToken) is Error validationError)
        {
            return validationError;
        }

        User user = User.Register(command.Username, passwordHasher.HashPassword(null!, command.Password));
        db.Users.Add(user);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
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
        app.MapPost("/api/users/register", async (
            RegisterUserCommand command,
            RegisterUserCommandHandler handler,
            CancellationToken cancellationToken) =>
            (await handler.Handle(command, cancellationToken)).ToCreated(_ => "/api/users/me"))
            .AllowAnonymous()
            .RequireRateLimiting(RateLimiting.AuthPolicy);
}

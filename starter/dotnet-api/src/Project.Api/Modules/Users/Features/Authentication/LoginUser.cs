using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Project.Api.Modules.Users.Database;
using Project.Api.Modules.Users.Domain.Users;
using Project.Common;
using Project.Common.Auth;
using Project.Common.Domain;
using Project.Common.Web;

namespace Project.Api.Modules.Users.Features.Authentication;

internal sealed record LoginUserCommand(string Username, string Password);

internal sealed record AuthTokenResponse(string AccessToken, string RefreshToken);

internal sealed class LoginUserCommandValidator : AbstractValidator<LoginUserCommand>
{
    public LoginUserCommandValidator()
    {
        RuleFor(command => command.Username).NotEmpty().MaximumLength(User.UsernameMaxLength);
        RuleFor(command => command.Password).NotEmpty().MaximumLength(User.PasswordMaxLength);
    }
}

internal sealed class LoginUserCommandHandler(
    UsersDbContext db,
    IPasswordHasher<User> passwordHasher,
    JwtProvider jwtProvider,
    IValidator<LoginUserCommand> validator,
    TimeProvider timeProvider)
{
    private static readonly string SameDurationHashForUnknownUsernames =
        new PasswordHasher<User>().HashPassword(null!, Guid.NewGuid().ToString());

    public async Task<Result<AuthTokenResponse>> Handle(LoginUserCommand command, CancellationToken cancellationToken)
    {
        if (await validator.ValidateToErrorAsync(command, cancellationToken) is Error validationError)
        {
            return validationError;
        }

        string username = User.Normalize(command.Username);
        User? user = await db.Users.SingleOrDefaultAsync(u => u.Username == username, cancellationToken);
        string hash = user?.PasswordHash ?? SameDurationHashForUnknownUsernames;
        PasswordVerificationResult check = passwordHasher.VerifyHashedPassword(user!, hash, command.Password);
        if (user is null || check == PasswordVerificationResult.Failed)
        {
            return UserErrors.InvalidCredentials;
        }

        if (check == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.ChangePasswordHash(passwordHasher.HashPassword(user, command.Password));
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        await db.RefreshTokens
            .Where(r => r.UserId == user.Id && r.ExpiresAt <= now)
            .ExecuteDeleteAsync(cancellationToken);

        string refreshToken = JwtProvider.CreateRefreshToken();
        DateTimeOffset expiresAt = now.AddDays(JwtOptions.RefreshTokenExpirationInDays);
        db.RefreshTokens.Add(RefreshToken.Create(user.Id, refreshToken, expiresAt));
        await db.SaveChangesAsync(cancellationToken);

        return new AuthTokenResponse(jwtProvider.CreateToken(user), refreshToken);
    }
}

internal sealed class LoginUserEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/users/login", LoginAsync)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimiting.AuthPolicy);

    private static async Task<Results<NoContent, ApiProblem>> LoginAsync(
        LoginUserCommand command,
        LoginUserCommandHandler handler,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        Result<AuthTokenResponse> result = await handler.Handle(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return new ApiProblem(result.Error!);
        }

        http.SetAuthCookies(result.Value!.AccessToken, result.Value.RefreshToken);
        return TypedResults.NoContent();
    }
}

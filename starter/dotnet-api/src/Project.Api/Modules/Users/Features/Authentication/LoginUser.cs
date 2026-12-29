using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Project.Api.Common;
using Project.Api.Common.Auth;
using Project.Api.Common.Database;
using Project.Api.Common.Domain;
using Project.Api.Common.Web;
using Project.Api.Modules.Users.Domain.Users;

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
    AppDbContext db,
    IPasswordHasher<User> passwords,
    JwtProvider jwtProvider,
    IValidator<LoginUserCommand> validator,
    TimeProvider clock)
{
    private static readonly string SameDurationHashForUnknownUsernames =
        new PasswordHasher<User>().HashPassword(null!, Guid.NewGuid().ToString());

    public async Task<Result<AuthTokenResponse>> Handle(LoginUserCommand command, CancellationToken ct)
    {
        if (await validator.ValidateToErrorAsync(command, ct) is Error validationError) return validationError;

        var username = User.Normalize(command.Username);
        var user = await db.Users.SingleOrDefaultAsync(u => u.Username == username, ct);
        var hash = user?.PasswordHash ?? SameDurationHashForUnknownUsernames;
        var check = passwords.VerifyHashedPassword(user!, hash, command.Password);
        if (user is null || check == PasswordVerificationResult.Failed) return UserErrors.InvalidCredentials;

        if (check == PasswordVerificationResult.SuccessRehashNeeded)
            user.ChangePasswordHash(passwords.HashPassword(user, command.Password));

        var now = clock.GetUtcNow();
        await db.RefreshTokens.Where(r => r.UserId == user.Id && r.ExpiresAt <= now).ExecuteDeleteAsync(ct);

        var refreshToken = JwtProvider.CreateRefreshToken();
        var expiresAt = now.AddDays(JwtOptions.RefreshTokenExpirationInDays);
        db.RefreshTokens.Add(RefreshToken.Create(user.Id, refreshToken, expiresAt));
        await db.SaveChangesAsync(ct);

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
        LoginUserCommand command, LoginUserCommandHandler handler, HttpContext http, CancellationToken ct)
    {
        var result = await handler.Handle(command, ct);
        if (!result.IsSuccess) return new ApiProblem(result.Error!);

        http.SetAuthCookies(result.Value!.AccessToken, result.Value.RefreshToken);
        return TypedResults.NoContent();
    }
}

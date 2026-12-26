namespace Project.Api.Modules.Accounts.Features.Authentication;

internal sealed record LoginResult(string AccessToken, string RefreshToken, AccountResponse Account);

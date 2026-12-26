namespace Project.Api.Common.Auth;

internal sealed class JwtOptions
{
    public const string SectionName = "Jwt";
    public const int SecretKeyMinLength = 64;

    public string Issuer { get; init; } = "Project.Api";
    public string Audience { get; init; } = "Project.Api";
    public string SecretKey { get; init; } = "";
    public int ExpirationInMinutes { get; init; } = 15;
}

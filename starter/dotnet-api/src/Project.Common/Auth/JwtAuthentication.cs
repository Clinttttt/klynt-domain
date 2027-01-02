using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace Project.Common.Auth;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";
    public const int SecretKeyMinLength = 64;
    public const int RefreshTokenExpirationInDays = 7;

    public string Issuer { get; init; } = "Project.Api";
    public string Audience { get; init; } = "Project.Api";
    public string SecretKey { get; init; } = "";
    public int ExpirationInMinutes { get; init; } = 15;
}

public static class JwtAuthentication
{
    public static IServiceCollection AddJwtAuthentication(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<JwtOptions>()
            .BindConfiguration(JwtOptions.SectionName)
            .Validate(jwt => jwt.SecretKey.Length >= JwtOptions.SecretKeyMinLength,
                $"Set Jwt:SecretKey to a random value of at least {JwtOptions.SecretKeyMinLength} characters. "
                + "On this PC: dotnet user-secrets set Jwt:SecretKey <value>")
            .ValidateOnStart();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
        {
            JwtOptions jwt = configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();

            options.MapInboundClaims = false;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = jwt.Issuer,
                ValidAudience = jwt.Audience,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SecretKey)),
                ValidAlgorithms = [SecurityAlgorithms.HmacSha512],
                ClockSkew = TimeSpan.FromSeconds(30),
                AuthenticationType = JwtBearerDefaults.AuthenticationScheme,
                NameClaimType = "name",
                RoleClaimType = "role",
            };
            options.Events = new JwtBearerEvents
            {
                OnMessageReceived = context =>
                {
                    context.Token = context.Request.Cookies[AuthCookies.AccessToken];
                    return Task.CompletedTask;
                },
            };
        });

        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        services.AddAntiforgery(options => options.HeaderName = Csrf.HeaderName);
        services.AddHttpContextAccessor();
        return services.AddScoped<CurrentUser>();
    }
}

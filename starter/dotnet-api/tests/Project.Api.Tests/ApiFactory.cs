using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Project.Api.Common.Database;
using Testcontainers.PostgreSql;

namespace Project.Api.Tests;

public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string JwtSecretKey = "a-key-for-tests-only-a-key-for-tests-only-a-key-for-tests-only-0";

    private readonly PostgreSqlContainer database = new PostgreSqlBuilder("postgres:18-alpine").Build();

    public HttpClient ClientFor(Guid? userId)
    {
        var client = CreateClient();
        if (userId is { } id) client.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, id.ToString());
        return client;
    }

    public async Task InitializeAsync()
    {
        ClientOptions.BaseAddress = new Uri("https://localhost");
        await database.StartAsync();
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
    }

    Task IAsyncLifetime.DisposeAsync() => database.DisposeAsync().AsTask();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Default", database.GetConnectionString());
        builder.UseSetting("Jwt:SecretKey", JwtSecretKey);
        builder.UseSetting("SignInAttemptsPerMinute", "1000");
        builder.ConfigureTestServices(services =>
        {
            services.AddAuthentication()
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, null);
            services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, bearer =>
                bearer.ForwardDefaultSelector = http =>
                    http.Request.Headers.ContainsKey(TestAuthHandler.UserHeader) ? TestAuthHandler.SchemeName : null);
        });
    }
}

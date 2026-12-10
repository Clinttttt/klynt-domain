using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Project.Api.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace Project.Api.Tests;

// The API against a real PostgreSQL in Docker, migrated once per test class. Match production's major version.
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer database = new PostgreSqlBuilder("postgres:18-alpine").Build();

    // A signed-in client for tests that are not about signing in; those use the real cookie through ClientFor(null).
    public HttpClient ClientFor(Guid? userId)
    {
        var client = CreateClient();
        if (userId is { } id) client.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, id.ToString());
        return client;
    }

    public async Task InitializeAsync()
    {
        ClientOptions.BaseAddress = new Uri("https://localhost");   // the sign-in cookie is Secure
        await database.StartAsync();
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
    }

    Task IAsyncLifetime.DisposeAsync() => database.DisposeAsync().AsTask();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Default", database.GetConnectionString());
        builder.UseSetting("SignInAttemptsPerMinute", "1000");
        builder.ConfigureTestServices(services =>
        {
            services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, null);
            services.Configure<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme, cookie =>
                cookie.ForwardDefaultSelector = http => http.Request.Headers.ContainsKey(TestAuthHandler.UserHeader) ? TestAuthHandler.SchemeName : null);
        });
    }
}

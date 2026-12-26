using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Project.Api.Infrastructure.Http;
using Project.Api.Infrastructure.Persistence;
using Project.Api.Modules.Accounts.Domain;
using DeleteExpiredSessions = Project.Api.Modules.Accounts.Features.DeleteExpiredSessions;

namespace Project.Api.Tests;

public sealed class AccountsTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private const string Password = "correct horse battery";

    [Fact]
    public async Task Register_sign_in_and_sign_out()
    {
        var username = await RegisterAsync();
        var (client, cookies) = await SignInAsync(username);
        Assert.Equal(username, await UsernameAsync(client));

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/session")).StatusCode);

        var thief = api.ClientFor(null);
        thief.DefaultRequestHeaders.Add("Cookie", cookies);
        Assert.Equal(HttpStatusCode.Unauthorized, (await thief.GetAsync("/api/auth/session")).StatusCode);
    }

    [Fact]
    public async Task A_change_without_the_csrf_header_is_refused()
    {
        var (client, _) = await SignInAsync(await RegisterAsync());
        client.DefaultRequestHeaders.Remove(Csrf.HeaderName);

        var response = await client.PostAsync("/api/auth/logout", null);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Csrf.TokenInvalid", await CodeAsync(response));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/session")).StatusCode);

        client.DefaultRequestHeaders.Add(Csrf.HeaderName, "wrong");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/auth/logout", null)).StatusCode);
    }

    [Fact]
    public async Task Unknown_username_and_wrong_password_look_the_same()
    {
        var known = await RegisterAsync();
        foreach (var (username, password) in new[] { (known, "wrong"), ("nobody", Password) })
        {
            var response = await LoginAsync(api.ClientFor(null), username, password);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("Accounts.InvalidCredentials", await CodeAsync(response));
            Assert.False(response.Headers.Contains("Set-Cookie"));
        }
    }

    [Fact]
    public async Task Unknown_username_costs_one_password_check_and_a_slowed_down_one_costs_none()
    {
        var passwords = new CountingPasswordHasher();
        await using var counted = api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IPasswordHasher<Account>>(passwords)));
        var client = counted.CreateClient();
        var username = NewUsername();

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            await LoginAsync(client, username, "wrong");
            Assert.Equal(attempt, passwords.Checks);
        }
        Assert.Equal(HttpStatusCode.TooManyRequests, (await LoginAsync(client, username, "wrong")).StatusCode);
        Assert.Equal(5, passwords.Checks);
    }

    [Fact]
    public async Task A_username_is_taken_in_any_letter_case()
    {
        var username = await RegisterAsync();

        var body = new { username = username.ToUpperInvariant(), password = Password };
        var response = await api.ClientFor(null).PostAsJsonAsync("/api/auth/register", body);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Accounts.UsernameTaken", await CodeAsync(response));
    }

    [Fact]
    public async Task Nobody_can_register_as_admin()
    {
        var body = new { username = NewUsername(), password = Password, role = "Admin" };
        var response = await api.ClientFor(null).PostAsJsonAsync("/api/auth/register", body);
        Assert.Equal("User", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("role").GetString());
    }

    [Fact]
    public async Task A_role_change_takes_effect_at_once()
    {
        var username = await RegisterAsync();
        var (before, _) = await SignInAsync(username);

        using var scope = api.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<AppDbContext>().Database;
        Assert.Equal(1, await database.ExecuteSqlAsync(
            $"UPDATE accounts SET role = 'Admin' WHERE username = {username}"));

        Assert.Equal(HttpStatusCode.Unauthorized, (await before.GetAsync("/api/auth/session")).StatusCode);
        var (after, _) = await SignInAsync(username);
        var session = await after.GetFromJsonAsync<JsonElement>("/api/auth/session");
        Assert.Equal("Admin", session.GetProperty("role").GetString());
    }

    [Fact]
    public async Task A_signed_out_request_gets_401_not_a_login_page()
    {
        var response = await api.ClientFor(null).GetAsync("/api/no-such-route");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Too_many_sign_in_attempts_return_429()
    {
        await using var limited = api.WithWebHostBuilder(builder => builder.UseSetting("SignInAttemptsPerMinute", "1"));
        var client = limited.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, "nobody", Password)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await LoginAsync(client, "nobody", Password)).StatusCode);
    }

    [Fact]
    public async Task Five_failed_sign_ins_slow_down_that_username_only()
    {
        var client = api.ClientFor(null);
        var bystander = await RegisterAsync();
        foreach (var username in new[] { await RegisterAsync(), NewUsername() })
        {
            for (var i = 0; i < 5; i++)
                Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, username, "wrong")).StatusCode);

            var response = await LoginAsync(client, username, Password);
            Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
            Assert.Equal("Accounts.TooManyFailedSignIns", await CodeAsync(response));
        }
        await SignInAsync(bystander);
    }

    [Fact]
    public async Task Password_checks_past_the_limit_get_429()
    {
        await using var limited = api.WithWebHostBuilder(builder => builder.UseSetting("PasswordChecksAtOnce", "1"));
        var client = limited.CreateClient();

        var statuses = await Task.WhenAll(Enumerable.Range(0, 20).Select(async _ =>
            (await LoginAsync(client, NewUsername(), Password)).StatusCode));
        Assert.Equal([HttpStatusCode.Unauthorized, HttpStatusCode.TooManyRequests], statuses.Distinct().Order());
    }

    [Fact]
    public async Task Two_servers_delete_expired_sessions_at_once_and_keep_live_ones()
    {
        var username = await RegisterAsync();
        var (client, _) = await SignInAsync(username);
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var accountId = await db.Accounts.Where(a => a.Username == username).Select(a => a.Id).SingleAsync();
        db.AccountSessions.Add(AccountSession.Start(accountId, TimeProvider.System.GetUtcNow().AddDays(-31)));
        await db.SaveChangesAsync();

        using var otherServer = api.Services.CreateScope();
        await Task.WhenAll(new[] { scope, otherServer }.Select(server =>
            server.ServiceProvider.GetRequiredService<DeleteExpiredSessions.Handler>().Handle(CancellationToken.None)));

        Assert.Equal(1, await db.AccountSessions.CountAsync(s => s.AccountId == accountId));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/session")).StatusCode);
    }

    [Fact]
    public async Task Handlers_resolve_and_openapi_describes_the_responses()
    {
        using var scope = api.Services.CreateScope();
        foreach (var handler in typeof(Program).Assembly.DefinedTypes.Where(type => type.Name == "Handler"))
            Assert.NotNull(scope.ServiceProvider.GetService(handler));

        var openApi = await api.ClientFor(null).GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        Assert.True(At(openApi, "components", "schemas").TryGetProperty("AccountsLoginCommand", out _));
        var signedIn = At(openApi, "paths", "/api/auth/login", "post", "responses", "200");
        Assert.EndsWith("/AccountResponse", At(signedIn, "content", "application/json", "schema", "$ref").GetString());
    }

    private static JsonElement At(JsonElement element, params string[] path) =>
        path.Aggregate(element, (current, name) => current.GetProperty(name));

    private static string NewUsername() => $"u{Guid.NewGuid():N}"[..20];

    private async Task<string> RegisterAsync()
    {
        var body = new { username = NewUsername(), password = Password };
        var response = await api.ClientFor(null).PostAsJsonAsync("/api/auth/register", body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return body.username;
    }

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string username, string password) =>
        client.PostAsJsonAsync("/api/auth/login", new { username, password });

    private async Task<(HttpClient Client, string Cookies)> SignInAsync(string username)
    {
        var client = api.ClientFor(null);
        var response = await LoginAsync(client, username, Password);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var cookies = response.Headers.GetValues("Set-Cookie").Select(cookie => cookie.Split(';')[0]).ToArray();
        var csrfToken = cookies.Select(cookie => cookie.Split('=', 2)).Single(pair => pair[0] == "XSRF-TOKEN")[1];
        client.DefaultRequestHeaders.Add(Csrf.HeaderName, csrfToken);
        return (client, string.Join("; ", cookies));
    }

    private static async Task<string?> UsernameAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<JsonElement>("/api/auth/session")).GetProperty("username").GetString();

    private static async Task<string?> CodeAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();

    private sealed class CountingPasswordHasher : PasswordHasher<Account>
    {
        public int Checks { get; private set; }

        public override PasswordVerificationResult VerifyHashedPassword(Account user, string hash, string password)
        {
            Checks++;
            return base.VerifyHashedPassword(user, hash, password);
        }
    }
}

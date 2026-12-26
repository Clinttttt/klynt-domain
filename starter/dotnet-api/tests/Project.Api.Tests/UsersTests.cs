using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Project.Api.Common.Auth;
using Project.Api.Common.Database;
using Project.Api.Modules.Users.Domain.Users;
using Project.Api.Modules.Users.Features.Authentication;

namespace Project.Api.Tests;

public sealed class UsersTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private const string Password = "correct horse battery";

    [Fact]
    public async Task Register_sign_in_and_sign_out()
    {
        var username = await RegisterAsync();
        var client = await SignInAsync(username);
        Assert.Equal(username, await UsernameAsync(client));

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/users/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/users/me")).StatusCode);
    }

    [Fact]
    public async Task A_refresh_token_works_once()
    {
        var username = await RegisterAsync();
        var firstToken = RefreshCookie(await LoginAsync(api.ClientFor(null), username, Password));

        var refreshed = await RefreshAsync(firstToken);
        Assert.Equal(HttpStatusCode.NoContent, refreshed.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(firstToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await RefreshAsync(RefreshCookie(refreshed))).StatusCode);
    }

    [Fact]
    public async Task Of_several_refreshes_at_once_only_one_succeeds()
    {
        var token = RefreshCookie(await LoginAsync(api.ClientFor(null), await RegisterAsync(), Password));

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => RefreshAsync(token)));
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.NoContent);
        Assert.All(responses, response => Assert.Contains(response.StatusCode,
            new[] { HttpStatusCode.NoContent, HttpStatusCode.Unauthorized, HttpStatusCode.Conflict }));
    }

    [Fact]
    public async Task An_expired_refresh_token_is_refused()
    {
        var username = await RegisterAsync();
        await using var lastWeek = api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<TimeProvider>(new FixedClock(DateTimeOffset.UtcNow.AddDays(-8)))));
        var token = RefreshCookie(await LoginAsync(lastWeek.CreateClient(), username, Password));

        var response = await RefreshAsync(token);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Users.InvalidRefreshToken", await CodeAsync(response));
    }

    [Fact]
    public async Task Signing_out_ends_the_refresh_token()
    {
        var username = await RegisterAsync();
        var token = RefreshCookie(await LoginAsync(api.ClientFor(null), username, Password));

        var signedOut = await PostWithCookieAsync("/api/users/logout", token);
        Assert.Equal(HttpStatusCode.NoContent, signedOut.StatusCode);
        Assert.All(signedOut.Headers.GetValues("Set-Cookie"), cookie =>
        {
            Assert.Contains("expires=Thu, 01 Jan 1970", cookie, StringComparison.Ordinal);
            Assert.DoesNotContain("max-age", cookie, StringComparison.Ordinal);
        });
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(token)).StatusCode);
    }

    [Fact]
    public async Task The_tokens_stay_out_of_reach_of_scripts()
    {
        var response = await LoginAsync(api.ClientFor(null), await RegisterAsync(), Password);
        var body = await response.Content.ReadAsStringAsync();

        foreach (var name in new[] { AuthCookies.AccessToken, AuthCookies.RefreshToken })
        {
            var cookie = response.Headers.GetValues("Set-Cookie")
                .Single(value => value.StartsWith(name, StringComparison.Ordinal));
            Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(cookie.Split(';')[0].Split('=', 2)[1], body, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task An_expired_token_and_one_signed_with_another_key_are_refused()
    {
        var now = TimeProvider.System.GetUtcNow();

        Assert.Equal(HttpStatusCode.OK, await SessionStatusAsync(ApiFactory.JwtSecretKey, now));
        Assert.Equal(HttpStatusCode.Unauthorized, await SessionStatusAsync(ApiFactory.JwtSecretKey, now.AddHours(-2)));
        Assert.Equal(HttpStatusCode.Unauthorized, await SessionStatusAsync(new string('x', 64), now));
    }

    [Fact]
    public async Task The_api_does_not_start_with_a_short_secret_key()
    {
        await using var app = api.WithWebHostBuilder(builder => builder.UseSetting("Jwt:SecretKey", "short"));
        Assert.Throws<OptionsValidationException>(() => app.CreateClient());
    }

    [Fact]
    public async Task A_change_without_the_csrf_header_is_refused()
    {
        var client = await SignInAsync(await RegisterAsync());
        client.DefaultRequestHeaders.Remove(Csrf.HeaderName);

        var response = await client.PostAsync("/api/users/logout", null);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Csrf.TokenInvalid", await CodeAsync(response));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/users/me")).StatusCode);

        client.DefaultRequestHeaders.Add(Csrf.HeaderName, "wrong");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/users/logout", null)).StatusCode);
    }

    [Fact]
    public async Task Unknown_username_and_wrong_password_look_the_same()
    {
        var known = await RegisterAsync();
        foreach (var (username, password) in new[] { (known, "wrong"), ("nobody", Password) })
        {
            var response = await LoginAsync(api.ClientFor(null), username, password);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("Users.InvalidCredentials", await CodeAsync(response));
            Assert.False(response.Headers.Contains("Set-Cookie"));
        }
    }

    [Fact]
    public async Task Unknown_username_costs_one_password_check_and_a_slowed_down_one_costs_none()
    {
        var passwords = new CountingPasswordHasher();
        await using var counted = api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IPasswordHasher<User>>(passwords)));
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
        var response = await api.ClientFor(null).PostAsJsonAsync("/api/users/register", body);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Users.UsernameTaken", await CodeAsync(response));
    }

    [Fact]
    public async Task Nobody_can_register_as_admin()
    {
        var body = new { username = NewUsername(), password = Password, role = "Admin" };
        await api.ClientFor(null).PostAsJsonAsync("/api/users/register", body);

        var user = await (await SignInAsync(body.username)).GetFromJsonAsync<JsonElement>("/api/users/me");
        Assert.Equal("User", user.GetProperty("role").GetString());
    }

    [Fact]
    public async Task A_role_change_takes_effect_at_the_next_refresh()
    {
        var username = await RegisterAsync();
        var token = RefreshCookie(await LoginAsync(api.ClientFor(null), username, Password));

        using var scope = api.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<AppDbContext>().Database;
        Assert.Equal(1, await database.ExecuteSqlAsync(
            $"UPDATE users.users SET role = 'Admin' WHERE username = {username}"));

        var accessToken = Cookie(await RefreshAsync(token), AuthCookies.AccessToken).Split('=', 2)[1];
        Assert.Equal("Admin", new JsonWebToken(accessToken).GetClaim("role").Value);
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
            Assert.Equal("Users.TooManyFailedLogins", await CodeAsync(response));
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
    public async Task Handlers_resolve_and_openapi_describes_the_responses()
    {
        using var scope = api.Services.CreateScope();
        foreach (var handler in typeof(Program).Assembly.DefinedTypes.Where(type =>
            type.Namespace?.Contains(".Features.") is true && type.Name.EndsWith("Handler", StringComparison.Ordinal)))
            Assert.NotNull(scope.ServiceProvider.GetService(handler));

        var openApi = await api.ClientFor(null).GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        Assert.True(At(openApi, "components", "schemas").TryGetProperty("LoginUserCommand", out _));
        var user = At(openApi, "paths", "/api/users/me", "get", "responses", "200");
        Assert.EndsWith("/UserResponse", At(user, "content", "application/json", "schema", "$ref").GetString());
    }

    private static JsonElement At(JsonElement element, params string[] path) =>
        path.Aggregate(element, (current, name) => current.GetProperty(name));

    private static string NewUsername() => $"u{Guid.NewGuid():N}"[..20];

    private async Task<string> RegisterAsync()
    {
        var body = new { username = NewUsername(), password = Password };
        var response = await api.ClientFor(null).PostAsJsonAsync("/api/users/register", body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return body.username;
    }

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string username, string password) =>
        client.PostAsJsonAsync("/api/users/login", new { username, password });

    private async Task<HttpClient> SignInAsync(string username)
    {
        var client = api.ClientFor(null);
        var response = await LoginAsync(client, username, Password);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        var cookies = response.Headers.GetValues("Set-Cookie").Select(cookie => cookie.Split(';')[0]).ToArray();
        var csrfToken = cookies.Select(cookie => cookie.Split('=', 2)).Single(pair => pair[0] == "XSRF-TOKEN")[1];
        client.DefaultRequestHeaders.Add(Csrf.HeaderName, csrfToken);
        return client;
    }

    private static string RefreshCookie(HttpResponseMessage response) => Cookie(response, AuthCookies.RefreshToken);

    private static string Cookie(HttpResponseMessage response, string name) =>
        response.Headers.GetValues("Set-Cookie").Select(cookie => cookie.Split(';')[0])
            .Single(cookie => cookie.StartsWith($"{name}=", StringComparison.Ordinal));

    private Task<HttpResponseMessage> RefreshAsync(string cookie) => PostWithCookieAsync("/api/users/refresh", cookie);

    private Task<HttpResponseMessage> PostWithCookieAsync(string path, string cookie)
    {
        var client = api.ClientFor(null);
        client.DefaultRequestHeaders.Add("Cookie", cookie);
        return client.PostAsync(path, null);
    }

    private async Task<HttpStatusCode> SessionStatusAsync(string secretKey, DateTimeOffset issuedAt)
    {
        var user = User.Register(NewUsername(), "hash");
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var options = Options.Create(new JwtOptions { SecretKey = secretKey });
        var token = new JwtProvider(options, new FixedClock(issuedAt)).CreateToken(user);
        var client = api.ClientFor(null);
        client.DefaultRequestHeaders.Add("Cookie", $"{AuthCookies.AccessToken}={token}");
        return (await client.GetAsync("/api/users/me")).StatusCode;
    }

    private static async Task<string?> UsernameAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<JsonElement>("/api/users/me")).GetProperty("username").GetString();

    private static async Task<string?> CodeAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class CountingPasswordHasher : PasswordHasher<User>
    {
        public int Checks { get; private set; }

        public override PasswordVerificationResult VerifyHashedPassword(User user, string hash, string password)
        {
            Checks++;
            return base.VerifyHashedPassword(user, hash, password);
        }
    }
}

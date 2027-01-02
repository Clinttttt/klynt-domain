using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Project.Api.Modules.Users.Database;
using Project.Api.Modules.Users.Domain.Users;
using Project.Api.Modules.Users.Features.Authentication;
using Project.Common.Auth;

namespace Project.IntegrationTests.Users;

public sealed class UsersTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private const string Password = "correct horse battery";

    [Fact]
    public async Task Register_sign_in_and_sign_out()
    {
        string username = await RegisterAsync();
        HttpClient client = await SignInAsync(username);
        Assert.Equal(username, await UsernameAsync(client));

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/users/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/users/me")).StatusCode);
    }

    [Fact]
    public async Task A_refresh_token_works_once()
    {
        string username = await RegisterAsync();
        string firstToken = RefreshCookie(await LoginAsync(api.ClientFor(null), username, Password));

        HttpResponseMessage refreshed = await RefreshAsync(firstToken);
        Assert.Equal(HttpStatusCode.NoContent, refreshed.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(firstToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await RefreshAsync(RefreshCookie(refreshed))).StatusCode);
    }

    [Fact]
    public async Task Of_several_refreshes_at_once_only_one_succeeds()
    {
        string token = RefreshCookie(await LoginAsync(api.ClientFor(null), await RegisterAsync(), Password));

        HttpResponseMessage[] responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => RefreshAsync(token)));
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.NoContent);
        Assert.All(responses, response => Assert.Contains(response.StatusCode,
            new[] { HttpStatusCode.NoContent, HttpStatusCode.Unauthorized, HttpStatusCode.Conflict }));
    }

    [Fact]
    public async Task An_expired_refresh_token_is_refused()
    {
        string username = await RegisterAsync();
        await using WebApplicationFactory<Program> lastWeek = api.With(services =>
            services.AddSingleton<TimeProvider>(new FixedClock(DateTimeOffset.UtcNow.AddDays(-8))));
        string token = RefreshCookie(await LoginAsync(lastWeek.CreateClient(), username, Password));

        HttpResponseMessage response = await RefreshAsync(token);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Users.InvalidRefreshToken", await CodeAsync(response));
    }

    [Fact]
    public async Task Signing_out_ends_the_refresh_token()
    {
        string username = await RegisterAsync();
        string token = RefreshCookie(await LoginAsync(api.ClientFor(null), username, Password));

        HttpResponseMessage signedOut = await PostWithCookieAsync("/api/users/logout", token);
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
        HttpResponseMessage response = await LoginAsync(api.ClientFor(null), await RegisterAsync(), Password);
        string body = await response.Content.ReadAsStringAsync();

        foreach (string name in new[] { AuthCookies.AccessToken, AuthCookies.RefreshToken })
        {
            string cookie = response.Headers.GetValues("Set-Cookie")
                .Single(value => value.StartsWith(name, StringComparison.Ordinal));
            Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(cookie.Split(';')[0].Split('=', 2)[1], body, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task An_expired_token_and_one_signed_with_another_key_are_refused()
    {
        DateTimeOffset now = TimeProvider.System.GetUtcNow();

        Assert.Equal(HttpStatusCode.OK, await SessionStatusAsync(ApiFactory.JwtSecretKey, now));
        Assert.Equal(HttpStatusCode.Unauthorized, await SessionStatusAsync(ApiFactory.JwtSecretKey, now.AddHours(-2)));
        Assert.Equal(HttpStatusCode.Unauthorized, await SessionStatusAsync(new string('x', 64), now));
    }

    [Fact]
    public async Task The_api_does_not_start_with_a_short_secret_key()
    {
        await using WebApplicationFactory<Program> app =
            api.WithWebHostBuilder(builder => builder.UseSetting("Jwt:SecretKey", "short"));
        Assert.Throws<OptionsValidationException>(() => app.CreateClient());
    }

    [Fact]
    public async Task A_change_without_the_csrf_header_is_refused()
    {
        HttpClient client = await SignInAsync(await RegisterAsync());
        client.DefaultRequestHeaders.Remove(Csrf.HeaderName);

        HttpResponseMessage response = await client.PostAsync("/api/users/logout", null);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Csrf.TokenInvalid", await CodeAsync(response));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/users/me")).StatusCode);

        client.DefaultRequestHeaders.Add(Csrf.HeaderName, "wrong");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/users/logout", null)).StatusCode);
    }

    [Fact]
    public async Task Unknown_username_and_wrong_password_look_the_same()
    {
        string known = await RegisterAsync();
        foreach ((string? username, string? password) in new[] { (known, "wrong"), ("nobody", Password) })
        {
            HttpResponseMessage response = await LoginAsync(api.ClientFor(null), username, password);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("Users.InvalidCredentials", await CodeAsync(response));
            Assert.False(response.Headers.Contains("Set-Cookie"));
        }
    }

    [Fact]
    public async Task Unknown_username_costs_one_password_check_like_a_known_one()
    {
        CountingPasswordHasher passwords = new();
        await using WebApplicationFactory<Program> counted = api.With(services =>
            services.AddSingleton<IPasswordHasher<User>>(passwords));
        HttpClient client = counted.CreateClient();
        string known = await RegisterAsync();

        await LoginAsync(client, NewUsername(), "wrong");
        Assert.Equal(1, passwords.Checks);
        await LoginAsync(client, known, "wrong");
        Assert.Equal(2, passwords.Checks);
    }

    [Fact]
    public async Task A_username_is_taken_in_any_letter_case()
    {
        string username = await RegisterAsync();

        var body = new { username = username.ToUpperInvariant(), password = Password };
        HttpResponseMessage response = await api.ClientFor(null).PostAsJsonAsync("/api/users/register", body);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Users.UsernameTaken", await CodeAsync(response));
    }

    [Fact]
    public async Task Nobody_can_register_as_admin()
    {
        var body = new { username = NewUsername(), password = Password, role = "Admin" };
        await api.ClientFor(null).PostAsJsonAsync("/api/users/register", body);

        JsonElement user = await (await SignInAsync(body.username)).GetFromJsonAsync<JsonElement>("/api/users/me");
        Assert.Equal("User", user.GetProperty("role").GetString());
    }

    [Fact]
    public async Task A_role_change_takes_effect_at_the_next_refresh()
    {
        string username = await RegisterAsync();
        string token = RefreshCookie(await LoginAsync(api.ClientFor(null), username, Password));

        using IServiceScope scope = api.Services.CreateScope();
        DatabaseFacade database = scope.ServiceProvider.GetRequiredService<UsersDbContext>().Database;
        Assert.Equal(1, await database.ExecuteSqlAsync(
            $"UPDATE users.users SET role = 'Admin' WHERE username = {username}"));

        string accessToken = Cookie(await RefreshAsync(token), AuthCookies.AccessToken).Split('=', 2)[1];
        Assert.Equal("Admin", new JsonWebToken(accessToken).GetClaim("role").Value);
    }

    [Fact]
    public async Task A_signed_out_request_gets_401_not_a_login_page()
    {
        HttpResponseMessage response = await api.ClientFor(null).GetAsync("/api/no-such-route");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Too_many_sign_in_attempts_return_429()
    {
        await using WebApplicationFactory<Program> limited =
            api.WithWebHostBuilder(builder => builder.UseSetting("SignInAttemptsPerMinute", "1"));
        HttpClient client = limited.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, "nobody", Password)).StatusCode);
        HttpResponseMessage limitedResponse = await LoginAsync(client, "nobody", Password);
        Assert.Equal(HttpStatusCode.TooManyRequests, limitedResponse.StatusCode);
        Assert.Equal("application/problem+json", limitedResponse.Content.Headers.ContentType?.MediaType);
        Assert.Equal(TimeSpan.FromMinutes(1), limitedResponse.Headers.RetryAfter?.Delta);
    }

    [Fact]
    public async Task Handlers_resolve_and_openapi_describes_the_responses()
    {
        using IServiceScope scope = api.Services.CreateScope();
        foreach (TypeInfo? handler in typeof(Program).Assembly.DefinedTypes.Where(type =>
            type.Namespace?.Contains(".Features.") is true && type.Name.EndsWith("Handler", StringComparison.Ordinal)))
        {
            Assert.NotNull(scope.ServiceProvider.GetService(handler));
        }

        JsonElement openApi = await api.ClientFor(null).GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        Assert.True(At(openApi, "components", "schemas").TryGetProperty("LoginUserCommand", out _));
        JsonElement user = At(openApi, "paths", "/api/users/me", "get", "responses", "200");
        Assert.EndsWith("/UserResponse", At(user, "content", "application/json", "schema", "$ref").GetString());
    }

    private static JsonElement At(JsonElement element, params string[] path) =>
        path.Aggregate(element, (current, name) => current.GetProperty(name));

    private static string NewUsername() => $"u{Guid.NewGuid():N}"[..20];

    private async Task<string> RegisterAsync()
    {
        var body = new { username = NewUsername(), password = Password };
        HttpResponseMessage response = await api.ClientFor(null).PostAsJsonAsync("/api/users/register", body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return body.username;
    }

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string username, string password) =>
        client.PostAsJsonAsync("/api/users/login", new { username, password });

    private async Task<HttpClient> SignInAsync(string username)
    {
        HttpClient client = api.ClientFor(null);
        HttpResponseMessage response = await LoginAsync(client, username, Password);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        string[] cookies = response.Headers.GetValues("Set-Cookie").Select(cookie => cookie.Split(';')[0]).ToArray();
        string csrfToken = cookies.Select(cookie => cookie.Split('=', 2)).Single(pair => pair[0] == "XSRF-TOKEN")[1];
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
        HttpClient client = api.ClientFor(null);
        client.DefaultRequestHeaders.Add("Cookie", cookie);
        return client.PostAsync(path, null);
    }

    private async Task<HttpStatusCode> SessionStatusAsync(string secretKey, DateTimeOffset issuedAt)
    {
        User user = User.Register(NewUsername(), "hash");
        using IServiceScope scope = api.Services.CreateScope();
        UsersDbContext db = scope.ServiceProvider.GetRequiredService<UsersDbContext>();
        db.Users.Add(user);
        await db.SaveChangesAsync();

        IOptions<JwtOptions> options = Options.Create(new JwtOptions { SecretKey = secretKey });
        string token = new JwtProvider(options, new FixedClock(issuedAt)).CreateToken(user);
        HttpClient client = api.ClientFor(null);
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

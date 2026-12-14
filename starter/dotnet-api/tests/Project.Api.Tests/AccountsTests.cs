using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Project.Api.Infrastructure.Http;
using Project.Api.Infrastructure.Persistence;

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

        using var stolen = new HttpRequestMessage(HttpMethod.Get, "/api/auth/session") { Headers = { { "Cookie", cookies } } };
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.ClientFor(null).SendAsync(stolen)).StatusCode);   // a copied cookie dies with the session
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
        var username = await RegisterAsync();
        foreach (var body in new[] { new { username, password = "wrong" }, new { username = "nobody", password = Password } })
        {
            var response = await api.ClientFor(null).PostAsJsonAsync("/api/auth/login", body);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("Accounts.InvalidCredentials", await CodeAsync(response));
            Assert.False(response.Headers.Contains("Set-Cookie"));
        }
    }

    [Fact]
    public async Task A_username_is_taken_in_any_letter_case()
    {
        var username = await RegisterAsync();

        var response = await api.ClientFor(null).PostAsJsonAsync("/api/auth/register", new { username = username.ToUpperInvariant(), password = Password });
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Accounts.UsernameTaken", await CodeAsync(response));
    }

    [Fact]
    public async Task Nobody_can_register_as_admin()
    {
        var username = NewUsername();
        var response = await api.ClientFor(null).PostAsJsonAsync("/api/auth/register", new { username, password = Password, role = "Admin" });
        Assert.Equal("User", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("role").GetString());
    }

    [Fact] // The SQL that makes the first admin. A role change ends the sessions that still carry the old role.
    public async Task A_role_change_takes_effect_at_once()
    {
        var username = await RegisterAsync();
        var (before, _) = await SignInAsync(username);

        using (var scope = api.Services.CreateScope())
            Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.ExecuteSqlAsync($"UPDATE accounts SET role = 'Admin' WHERE username = {username}"));

        Assert.Equal(HttpStatusCode.Unauthorized, (await before.GetAsync("/api/auth/session")).StatusCode);
        var (after, _) = await SignInAsync(username);
        Assert.Equal("Admin", (await after.GetFromJsonAsync<JsonElement>("/api/auth/session")).GetProperty("role").GetString());
    }

    [Fact] // Cookie sign-in redirects to a login page by default; an API has none.
    public async Task A_signed_out_request_gets_401_not_a_login_page() =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.ClientFor(null).GetAsync("/api/no-such-route")).StatusCode);

    [Fact]
    public async Task Too_many_sign_in_attempts_return_429()
    {
        await using var limited = api.WithWebHostBuilder(builder => builder.UseSetting("SignInAttemptsPerMinute", "1"));
        var client = limited.CreateClient();
        var body = new { username = "nobody", password = Password };

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/login", body)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PostAsJsonAsync("/api/auth/login", body)).StatusCode);
    }

    [Fact] // Wiring: every handler resolves, and the OpenAPI document names each schema after its module and use case.
    public async Task Handlers_resolve_and_openapi_describes_the_responses()
    {
        using var scope = api.Services.CreateScope();
        foreach (var handler in typeof(Program).Assembly.DefinedTypes.Where(type => type.Name == "Handler"))
            Assert.NotNull(scope.ServiceProvider.GetService(handler));

        var openApi = await api.ClientFor(null).GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        Assert.True(openApi.GetProperty("components").GetProperty("schemas").TryGetProperty("AccountsLoginCommand", out _));
        var responses = openApi.GetProperty("paths").GetProperty("/api/auth/login").GetProperty("post").GetProperty("responses");
        Assert.EndsWith("/AccountResponse", responses.GetProperty("200").GetProperty("content").GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString());
    }

    private static string NewUsername() => $"u{Guid.NewGuid():N}"[..20];

    private async Task<string> RegisterAsync()
    {
        var username = NewUsername();
        var response = await api.ClientFor(null).PostAsJsonAsync("/api/auth/register", new { username, password = Password });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return username;
    }

    // Does what a browser frontend does: keeps the cookies and repeats XSRF-TOKEN in the header.
    private async Task<(HttpClient Client, string Cookies)> SignInAsync(string username)
    {
        var client = api.ClientFor(null);
        var response = await client.PostAsJsonAsync("/api/auth/login", new { username, password = Password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var cookies = response.Headers.GetValues("Set-Cookie").Select(cookie => cookie.Split(';')[0]).ToArray();
        client.DefaultRequestHeaders.Add(Csrf.HeaderName, cookies.Single(cookie => cookie.StartsWith("XSRF-TOKEN=", StringComparison.Ordinal))["XSRF-TOKEN=".Length..]);
        return (client, string.Join("; ", cookies));
    }

    private static async Task<string?> UsernameAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<JsonElement>("/api/auth/session")).GetProperty("username").GetString();

    private static async Task<string?> CodeAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();
}

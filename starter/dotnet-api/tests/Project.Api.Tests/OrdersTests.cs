using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Project.Api.Infrastructure.Persistence;

namespace Project.Api.Tests;

public sealed class OrdersTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Place_get_and_cancel_an_order()
    {
        var client = api.ClientFor(Guid.CreateVersion7());
        var id = await PlaceAsync(client);

        Assert.Equal("Placed", (await client.GetFromJsonAsync<JsonElement>($"/api/orders/{id}")).GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"/api/orders/{id}/cancel", null)).StatusCode);
        Assert.Equal("Cancelled", (await client.GetFromJsonAsync<JsonElement>($"/api/orders/{id}")).GetProperty("status").GetString());

        var again = await client.PostAsync($"/api/orders/{id}/cancel", null);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("Orders.AlreadyCancelled", (await again.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }

    [Fact] // The second request has read the order when the first one saves, so it must not overwrite that change.
    public async Task Of_two_cancels_at_once_the_second_gets_409()
    {
        var user = Guid.CreateVersion7();
        var first = api.ClientFor(user);
        var id = await PlaceAsync(first);
        HttpResponseMessage? firstAnswer = null;
        var firstCancels = new BeforeSave(async () => firstAnswer = await first.PostAsync($"/api/orders/{id}/cancel", null));
        await using var app = api.WithWebHostBuilder(web => web.ConfigureTestServices(services =>
            services.ConfigureDbContext<AppDbContext>(db => db.AddInterceptors(firstCancels))));
        var second = app.CreateClient();
        second.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, user.ToString());

        var secondAnswer = await second.PostAsync($"/api/orders/{id}/cancel", null);

        Assert.Equal(HttpStatusCode.NoContent, firstAnswer?.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, secondAnswer.StatusCode);
        Assert.Equal("Conflict.ChangedMeanwhile", (await secondAnswer.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }

    [Fact] // Ownership is scoped in the handler: another user's order does not exist for them.
    public async Task Another_users_order_is_not_found()
    {
        var id = await PlaceAsync(api.ClientFor(Guid.CreateVersion7()));

        var response = await api.ClientFor(Guid.CreateVersion7()).GetAsync($"/api/orders/{id}");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("Orders.NotFound", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Invalid_input_returns_400_with_errors_per_field()
    {
        var response = await api.ClientFor(Guid.CreateVersion7()).PostAsJsonAsync("/api/orders", new { reference = "", quantity = 0 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Validation.Failed", problem.GetProperty("code").GetString());
        var errors = problem.GetProperty("errors");
        Assert.True(errors.TryGetProperty("reference", out _));
        Assert.True(errors.TryGetProperty("quantity", out _));
    }

    [Fact]
    public async Task Malformed_json_returns_400()
    {
        using var body = new StringContent("{", Encoding.UTF8, "application/json");
        Assert.Equal(HttpStatusCode.BadRequest, (await api.ClientFor(Guid.CreateVersion7()).PostAsync("/api/orders", body)).StatusCode);
    }

    [Fact]
    public async Task Anonymous_request_returns_401_problem_details()
    {
        var response = await api.ClientFor(null).GetAsync($"/api/orders/{Guid.CreateVersion7()}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    // Runs another request after this one has read its rows and before it saves them.
    private sealed class BeforeSave(Func<Task> run) : SaveChangesInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            await run();
            return result;
        }
    }

    private static async Task<Guid> PlaceAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/orders", new { reference = "A-1", quantity = 2 });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }
}

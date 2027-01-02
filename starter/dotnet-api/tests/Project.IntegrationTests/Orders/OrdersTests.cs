using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Project.Api.Modules.Orders.Database;

namespace Project.IntegrationTests.Orders;

public sealed class OrdersTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Place_get_and_cancel_an_order()
    {
        HttpClient client = api.ClientFor(Guid.CreateVersion7());
        Guid id = await PlaceAsync(client);

        Assert.Equal("Placed", await StatusAsync(client, id));
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"/api/orders/{id}/cancel", null)).StatusCode);
        Assert.Equal("Cancelled", await StatusAsync(client, id));

        HttpResponseMessage again = await client.PostAsync($"/api/orders/{id}/cancel", null);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("Orders.AlreadyCancelled", await CodeAsync(again));
    }

    [Fact]
    public async Task Of_two_cancels_at_once_the_second_gets_409()
    {
        Guid user = Guid.CreateVersion7();
        HttpClient first = api.ClientFor(user);
        Guid id = await PlaceAsync(first);
        HttpResponseMessage? firstAnswer = null;
        BeforeSave firstCancelsMeanwhile = new(async () =>
            firstAnswer = await first.PostAsync($"/api/orders/{id}/cancel", null));
        await using WebApplicationFactory<Program> app = api.With(services =>
            services.ConfigureDbContext<OrdersDbContext>(db => db.AddInterceptors(firstCancelsMeanwhile)));
        HttpClient second = app.CreateClient();
        second.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, user.ToString());

        HttpResponseMessage secondAnswer = await second.PostAsync($"/api/orders/{id}/cancel", null);

        Assert.Equal(HttpStatusCode.NoContent, firstAnswer?.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, secondAnswer.StatusCode);
        Assert.Equal("Conflict.ChangedMeanwhile", await CodeAsync(secondAnswer));
    }

    [Fact]
    public async Task Another_users_order_is_not_found()
    {
        Guid id = await PlaceAsync(api.ClientFor(Guid.CreateVersion7()));

        HttpResponseMessage response = await api.ClientFor(Guid.CreateVersion7()).GetAsync($"/api/orders/{id}");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("Orders.NotFound", await CodeAsync(response));
    }

    [Fact]
    public async Task Invalid_input_returns_400_with_errors_per_field()
    {
        HttpClient client = api.ClientFor(Guid.CreateVersion7());
        HttpResponseMessage response =
            await client.PostAsJsonAsync("/api/orders", new { reference = "", quantity = 0 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        JsonElement problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Validation.Failed", problem.GetProperty("code").GetString());
        JsonElement errors = problem.GetProperty("errors");
        Assert.True(errors.TryGetProperty("reference", out _));
        Assert.True(errors.TryGetProperty("quantity", out _));
    }

    [Fact]
    public async Task Malformed_json_returns_400()
    {
        using StringContent body = new StringContent("{", Encoding.UTF8, "application/json");
        HttpResponseMessage response = await api.ClientFor(Guid.CreateVersion7()).PostAsync("/api/orders", body);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Anonymous_request_returns_401_problem_details()
    {
        HttpResponseMessage response = await api.ClientFor(null).GetAsync($"/api/orders/{Guid.CreateVersion7()}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    private sealed class BeforeSave(Func<Task> run) : SaveChangesInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            await run();
            return result;
        }
    }

    private static async Task<Guid> PlaceAsync(HttpClient client)
    {
        HttpResponseMessage response =
            await client.PostAsJsonAsync("/api/orders", new { reference = "A-1", quantity = 2 });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task<string?> StatusAsync(HttpClient client, Guid id) =>
        (await client.GetFromJsonAsync<JsonElement>($"/api/orders/{id}")).GetProperty("status").GetString();

    private static async Task<string?> CodeAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();
}

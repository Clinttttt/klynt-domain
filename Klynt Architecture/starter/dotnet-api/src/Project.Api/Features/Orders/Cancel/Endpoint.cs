using Project.Api.Abstractions;
using Project.Api.Infrastructure.Http;

namespace Project.Api.Features.Orders.Cancel;

internal sealed class Endpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/orders/{id:guid}/cancel",
            async (Guid id, Handler handler, CancellationToken ct) => (await handler.Handle(new Command(id), ct)).ToHttpResult())
           .Produces(204).ProducesProblem(404).ProducesProblem(409);
}

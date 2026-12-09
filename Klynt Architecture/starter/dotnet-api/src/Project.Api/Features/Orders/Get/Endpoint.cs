using Project.Api.Abstractions;
using Project.Api.Infrastructure.Http;

namespace Project.Api.Features.Orders.Get;

internal sealed class Endpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/orders/{id:guid}",
            async (Guid id, Handler handler, CancellationToken ct) => (await handler.Handle(new Query(id), ct)).ToHttpResult())
           .Produces<Response>().ProducesProblem(404);
}

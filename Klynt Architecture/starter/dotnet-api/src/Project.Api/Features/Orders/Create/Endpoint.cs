using Project.Api.Abstractions;
using Project.Api.Infrastructure.Http;

namespace Project.Api.Features.Orders.Create;

internal sealed class Endpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/orders",
                async (Command command, Handler handler, CancellationToken ct) =>
                    (await handler.Handle(command, ct)).ToHttpResult(created => TypedResults.Created($"/api/orders/{created.Id}", created)))
           .AddEndpointFilter<ValidationFilter<Command>>()
           .Produces<Response>(201).ProducesValidationProblem();
}

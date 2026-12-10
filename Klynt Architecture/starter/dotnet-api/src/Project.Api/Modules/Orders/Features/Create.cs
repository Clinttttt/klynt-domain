using FluentValidation;
using Project.Api.Abstractions;
using Project.Api.Domain.Common;
using Project.Api.Infrastructure.Authentication;
using Project.Api.Infrastructure.Http;
using Project.Api.Infrastructure.Persistence;
using Project.Api.Modules.Orders.Domain;

namespace Project.Api.Modules.Orders.Features.Create;

internal sealed record Command(string Reference, int Quantity);

internal sealed record Response(Guid Id);

internal sealed class Validator : AbstractValidator<Command>
{
    public Validator()
    {
        RuleFor(command => command.Reference).NotEmpty().MaximumLength(40);
        RuleFor(command => command.Quantity).InclusiveBetween(1, 100);
    }
}

internal sealed class Handler(AppDbContext db, CurrentUser user)
{
    public async Task<Result<Response>> Handle(Command command, CancellationToken ct)
    {
        var order = Order.Place(user.Id, command.Reference, command.Quantity);
        db.Orders.Add(order);
        await db.SaveChangesAsync(ct);
        return new Response(order.Id);
    }
}

internal sealed class Endpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/orders",
                async (Command command, Handler handler, CancellationToken ct) =>
                    (await handler.Handle(command, ct)).ToCreated(created => $"/api/orders/{created.Id}"))
           .AddEndpointFilter<ValidationFilter<Command>>();
}

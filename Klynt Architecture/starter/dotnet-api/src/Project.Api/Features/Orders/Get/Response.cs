namespace Project.Api.Features.Orders.Get;

internal sealed record Response(Guid Id, string Reference, int Quantity, string Status, DateTimeOffset? CancelledAt);

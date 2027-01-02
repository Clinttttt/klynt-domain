using Project.Api.Modules.Inventory.Domain.Stock;
using Project.Common.Domain;

namespace Project.Api.Modules.Inventory.Domain.Reservations;

internal enum ReservationStatus { Reserved, Rejected, Released }

internal sealed record StockReservationLine(Guid ProductId, int Quantity);

internal sealed class StockReservation : Entity
{
    private readonly List<StockReservationLine> lines = [];

    private StockReservation() { }

    public Guid OrderId { get; private set; }
    public ReservationStatus Status { get; private set; }
    public IReadOnlyList<StockReservationLine> Lines => lines;

    public static Result<StockReservation> Reserve(
        Guid orderId, IReadOnlyCollection<StockReservationLine> lines, IReadOnlyCollection<StockItem> stockItems)
    {
        StockReservation reservation = new() { OrderId = orderId };
        if (!lines.All(line => StockOf(line, stockItems)?.CanReserve(line.Quantity) is true))
        {
            reservation.Status = ReservationStatus.Rejected;
            reservation.Raise(new OrderStockRejectedDomainEvent(orderId));
            return reservation;
        }

        foreach (StockReservationLine line in lines)
        {
            if (StockOf(line, stockItems)!.Reserve(line.Quantity).Error is Error error)
            {
                return error;
            }

            reservation.lines.Add(line);
        }

        reservation.Raise(new OrderStockReservedDomainEvent(orderId));
        return reservation;
    }

    public static StockReservation CancelledBeforeReserved(Guid orderId) =>
        new() { OrderId = orderId, Status = ReservationStatus.Released };

    public void Release(IReadOnlyCollection<StockItem> stockItems)
    {
        if (Status != ReservationStatus.Reserved)
        {
            return;
        }

        foreach (StockReservationLine line in lines)
        {
            StockOf(line, stockItems)!.Release(line.Quantity);
        }

        Status = ReservationStatus.Released;
    }

    private static StockItem? StockOf(StockReservationLine line, IReadOnlyCollection<StockItem> stockItems) =>
        stockItems.SingleOrDefault(item => item.ProductId == line.ProductId);
}

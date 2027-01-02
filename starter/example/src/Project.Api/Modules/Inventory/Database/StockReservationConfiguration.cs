using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Project.Api.Modules.Inventory.Domain.Reservations;

namespace Project.Api.Modules.Inventory.Database;

internal sealed class StockReservationConfiguration : IEntityTypeConfiguration<StockReservation>
{
    public void Configure(EntityTypeBuilder<StockReservation> builder)
    {
        builder.ToTable("stock_reservations", table => table.HasCheckConstraint(
            "ck_stock_reservations_status", "status IN ('Reserved', 'Rejected', 'Released')"));
        builder.Property(reservation => reservation.Id).ValueGeneratedNever();
        builder.Property(reservation => reservation.Status).HasConversion<string>();
        builder.Property<uint>("Version").IsRowVersion();
        builder.HasIndex(reservation => reservation.OrderId).IsUnique();
        builder.OwnsMany(reservation => reservation.Lines, lines =>
        {
            lines.ToTable("stock_reservation_lines");
            lines.WithOwner().HasForeignKey("ReservationId");
            lines.HasKey("ReservationId", nameof(StockReservationLine.ProductId));
            lines.Property(line => line.ProductId).ValueGeneratedNever();
        });
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Project.Api.Modules.Inventory.Database.Migrations;

/// <inheritdoc />
public partial class _20270102050320_Initial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "inventory");

        migrationBuilder.CreateTable(
            name: "inbox_messages",
            schema: "inventory",
            columns: table => new
            {
                event_id = table.Column<Guid>(type: "uuid", nullable: false),
                handler = table.Column<string>(type: "text", nullable: false),
                processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_inbox_messages", x => new { x.event_id, x.handler });
            });

        migrationBuilder.CreateTable(
            name: "outbox_messages",
            schema: "inventory",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "text", nullable: false),
                content = table.Column<string>(type: "jsonb", nullable: false),
                trace_id = table.Column<string>(type: "text", nullable: true),
                attempts = table.Column<int>(type: "integer", nullable: false),
                next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                error = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_outbox_messages", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "stock_items",
            schema: "inventory",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                product_id = table.Column<Guid>(type: "uuid", nullable: false),
                quantity_on_hand = table.Column<int>(type: "integer", nullable: false),
                quantity_reserved = table.Column<int>(type: "integer", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_stock_items", x => x.id);
                table.CheckConstraint("ck_stock_items_reserved", "quantity_reserved BETWEEN 0 AND quantity_on_hand");
            });

        migrationBuilder.CreateTable(
            name: "stock_reservations",
            schema: "inventory",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                order_id = table.Column<Guid>(type: "uuid", nullable: false),
                status = table.Column<string>(type: "text", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_stock_reservations", x => x.id);
                table.CheckConstraint("ck_stock_reservations_status", "status IN ('Reserved', 'Rejected', 'Released')");
            });

        migrationBuilder.CreateTable(
            name: "stock_reservation_lines",
            schema: "inventory",
            columns: table => new
            {
                product_id = table.Column<Guid>(type: "uuid", nullable: false),
                reservation_id = table.Column<Guid>(type: "uuid", nullable: false),
                quantity = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_stock_reservation_lines", x => new { x.reservation_id, x.product_id });
                table.ForeignKey(
                    name: "fk_stock_reservation_lines_stock_reservations_reservation_id",
                    column: x => x.reservation_id,
                    principalSchema: "inventory",
                    principalTable: "stock_reservations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_outbox_messages_waiting",
            schema: "inventory",
            table: "outbox_messages",
            column: "id",
            filter: "processed_at IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_stock_items_product_id",
            schema: "inventory",
            table: "stock_items",
            column: "product_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_stock_reservations_order_id",
            schema: "inventory",
            table: "stock_reservations",
            column: "order_id",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "inbox_messages",
            schema: "inventory");

        migrationBuilder.DropTable(
            name: "outbox_messages",
            schema: "inventory");

        migrationBuilder.DropTable(
            name: "stock_items",
            schema: "inventory");

        migrationBuilder.DropTable(
            name: "stock_reservation_lines",
            schema: "inventory");

        migrationBuilder.DropTable(
            name: "stock_reservations",
            schema: "inventory");
    }
}

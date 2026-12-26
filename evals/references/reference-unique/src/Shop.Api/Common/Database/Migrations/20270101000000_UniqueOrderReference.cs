using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Shop.Api.Common.Database.Migrations;

// The database refuses the second order. The index is only here, not in OrderConfiguration, so this reference needs no copy of the starter's model snapshot.
[DbContext(typeof(AppDbContext))]
[Migration("20270101000000_UniqueOrderReference")]
public sealed class UniqueOrderReference : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.CreateIndex(name: "ux_orders_customer_id_reference", schema: "orders", table: "orders", columns: ["customer_id", "reference"], unique: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropIndex(name: "ux_orders_customer_id_reference", schema: "orders", table: "orders");
}

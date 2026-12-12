using System;

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gearnix.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddStockReservations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "stock_reservations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sku_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stock_reservations", x => x.id);
                    table.CheckConstraint("ck_stock_reservations_quantity_positive", "quantity > 0");
                    table.CheckConstraint("ck_stock_reservations_status", "status IN ('Active', 'Committed', 'Released', 'Shipped')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_stock_reservations_order_id_sku_id",
                table: "stock_reservations",
                columns: new[] { "order_id", "sku_id" },
                unique: true);

            // Written in SQL, as on stock_movements: EF Core would need (sku_id, warehouse_id) as an alternate key on
            // stock_items. A reservation always holds units of a real stock item.
            migrationBuilder.Sql(
                """
                ALTER TABLE stock_reservations
                    ADD CONSTRAINT fk_stock_reservations_stock_items_sku_id_warehouse_id
                    FOREIGN KEY (sku_id, warehouse_id) REFERENCES stock_items (sku_id, warehouse_id)
                    ON DELETE RESTRICT;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "stock_reservations");
        }
    }
}

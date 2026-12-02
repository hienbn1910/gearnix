using System;

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gearnix.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddStockMovements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "stock_movements",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sku_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "text", nullable: false),
                    quantity_delta = table.Column<int>(type: "integer", nullable: false),
                    on_hand_after = table.Column<int>(type: "integer", nullable: false),
                    reference_type = table.Column<string>(type: "text", nullable: true),
                    reference_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reason = table.Column<string>(type: "text", nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stock_movements", x => x.id);
                    table.CheckConstraint("ck_stock_movements_on_hand_after_non_negative", "on_hand_after >= 0");
                    table.CheckConstraint("ck_stock_movements_quantity_delta_non_zero", "quantity_delta <> 0");
                    table.CheckConstraint("ck_stock_movements_type", "type IN ('Receipt', 'Shipment', 'Adjustment')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_sku_id_warehouse_id_created_at_id",
                table: "stock_movements",
                columns: new[] { "sku_id", "warehouse_id", "created_at", "id" });

            // Written in SQL: EF Core would need (sku_id, warehouse_id) as an alternate key on stock_items, which would
            // replace its unique index from W2-02. PostgreSQL accepts a unique index as the referenced key.
            migrationBuilder.Sql(
                """
                ALTER TABLE stock_movements
                    ADD CONSTRAINT fk_stock_movements_stock_items_sku_id_warehouse_id
                    FOREIGN KEY (sku_id, warehouse_id) REFERENCES stock_items (sku_id, warehouse_id)
                    ON DELETE RESTRICT;
                """);

            // The stock ledger is append-only (ADR 0002): the database itself refuses to change or remove a movement,
            // even if application code had a bug. A mistake is corrected by a new movement (an adjustment).
            migrationBuilder.Sql(
                """
                CREATE FUNCTION stock_movements_append_only() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'stock_movements is append-only: % is not allowed', TG_OP;
                END;
                $$;

                CREATE TRIGGER stock_movements_no_update_or_delete
                    BEFORE UPDATE OR DELETE ON stock_movements
                    FOR EACH ROW EXECUTE FUNCTION stock_movements_append_only();

                CREATE TRIGGER stock_movements_no_truncate
                    BEFORE TRUNCATE ON stock_movements
                    FOR EACH STATEMENT EXECUTE FUNCTION stock_movements_append_only();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "stock_movements");

            // Dropping the table removes its triggers; the function stands alone.
            migrationBuilder.Sql("DROP FUNCTION stock_movements_append_only();");
        }
    }
}

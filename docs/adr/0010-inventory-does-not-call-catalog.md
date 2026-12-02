---
status: accepted
---

# Inventory does not call Catalog

The storefront shows stock status on the product page (W2-06), so Catalog depends on Inventory. If Inventory also called Catalog, for example to check that a SKU in a goods receipt exists, the two modules would depend on each other, which `Workflow.md` §5.3 forbids ("No cycles"). So the dependency between them points one way only: **Catalog → Inventory**. Inventory never calls a Catalog service and never reads Catalog tables. It knows SKUs only as ids:

- **Is the SKU real?** The database decides. `stock_items.sku_id` has a foreign key to `skus` (W2-02). A goods receipt for an unknown SKU breaks that key (SQLSTATE `23503`). Inventory rolls the receipt back and returns `400 sku_not_found`.
- **Seeding.** The seed data names SKUs by code (e.g. `FLASH-DEAL-1`). The seed command sits outside the modules. It gets the code → id map from the Catalog side and hands the ids to Inventory's stock seeder.

## Considered Options

- **Inventory calls `ICatalogService` to check the SKUs (rejected).** The error could name the wrong line, but the modules would form a cycle once Catalog calls Inventory for stock status.
- **Inventory reads the `skus` table itself (rejected).** This breaks `Rule.md` §2: a module uses another module's data only through its service.
- **Rely on the foreign key (chosen).** There is no cycle, and the check is atomic with the write, so a SKU cannot vanish between a check and the insert.

## Consequences

- **`sku_not_found` does not say which line is wrong.** That is acceptable, because the admin form (W2-07) only offers existing SKUs.
- **Inventory does not know whether a SKU is active.** Goods receipts for inactive SKUs are allowed. Any rule that needs SKU data, such as "only active SKUs can be reserved", belongs to the caller (Ordering at checkout), which already reads Catalog.
- **New Inventory features must follow the same rule.** If one ever seems to need Catalog data, the data is passed in by the caller, or the design is revisited here. A read-only screen that shows Inventory data with Catalog data, such as the stock overview, is put together outside the modules (ADR 0011).

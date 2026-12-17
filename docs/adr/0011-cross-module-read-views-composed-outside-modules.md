---
status: accepted
---

# Cross-module read views are composed outside the modules

Some admin screens need data that belongs to several modules. The stock overview (W2-05) shows Inventory's quantities next to Catalog's SKU code and product name. The stock ledger shows the acting user's name, which belongs to Identity. Inventory may not call Catalog (ADR 0010) and no module may read another module's tables (`Rule.md` §2). So these views are put together in `src/Api/Composition/`, which sits outside `Modules/` and holds the views' controller and composition service. The service asks one module for a page, then asks the other modules **once for the whole page** for the extra fields by id, and joins the results in memory.

Composition code is **read-only**. It calls only the modules' public service interfaces (`IInventoryService`, `ICatalogService`, `IIdentityService` and, since W4-04, `IOrderingService`). It opens no transaction, holds no `DbContext` and contains no business rules. No module ever calls it.

## Considered Options

- **Return ids only and let the admin app look up the names (rejected).** The backend would stay simple, but every screen would need extra requests and its own join code, and the API would be hard to read on its own.
- **Inventory joins the `skus` table in SQL (rejected).** It is the fastest option, but it breaks ADR 0010 and `Rule.md` §2, and Inventory would depend on Catalog's schema.
- **Compose in the Catalog module, since Catalog → Inventory is already allowed (rejected).** Catalog would then own a warehouse screen and also depend on Identity.
- **Compose outside the modules (chosen).** It is the same idea as the seed command (ADR 0010). The modules stay independent and the API returns a complete view.

## Consequences

- **One extra query per page and per module.** The extra fields are fetched in one batched query, at most one page (100 ids). Nothing is queried per row.
- **Sorting and filtering use only the owning module's data.** The stock overview cannot sort by SKU code, because Inventory does not have it. It sorts by `Available`, then warehouse code.
- **Missing data is a bug, not an empty field.** A stock item's SKU always exists (foreign key, SKUs are never deleted). If Catalog returns no summary for it, the composition throws, so the response fails with `500` and is logged.
- **Later screens follow the same rule.** The staff's order list and order page (W4-04) do: Ordering gives the orders, Identity the customer names and Inventory the warehouse codes.

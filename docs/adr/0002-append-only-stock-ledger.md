---
status: accepted
---

# Append-only stock ledger, enforced by the database

The core promise says every stock change is traceable. So every change to a stock item's `OnHand` writes a **stock movement** in the same transaction, and the **stock ledger** (`stock_movements`) is append-only: a movement is never changed or removed. A mistake is corrected by a new movement, such as an adjustment (W2-04). For every stock item, `SUM(QuantityDelta) == OnHand`.

We enforce "append-only" in the database, not only in code. A trigger on `stock_movements` raises an error on every `UPDATE` and `DELETE` (row level) and on `TRUNCATE` (statement level). The ledger therefore stays trustworthy even if application code has a bug, or someone edits rows by hand. Each movement also stores `OnHandAfter`, so the ledger reads like a bank statement. Constraints keep the rows meaningful:
- `QuantityDelta <> 0`;
- `OnHandAfter >= 0`;
- `Type` is one of `Receipt`, `Shipment`, `Adjustment`;
- `(SkuId, WarehouseId)` must be an existing stock item.

## Considered Options

- **Convention only (rejected).** No code path updates or deletes movements, and code review guards it. That is invisible to the database, so a single mistaken `ExecuteUpdate`, a migration or a manual fix would silently rewrite history.
- **Database permissions (rejected).** A separate database role without `UPDATE`/`DELETE` rights on the table would also work. But the app, its migrations and the tests use one role, and splitting roles adds deployment work for a single-server project.
- **Trigger (chosen).** It is one function and two triggers, created in the migration that creates the table, and it is proven by tests that try each forbidden statement.
- **Event sourcing, where `OnHand` is computed from the ledger (rejected).** Stock checks at checkout need one fast row and an atomic conditional update (§7.2). Summing the ledger on every reservation would be slow and harder to make race-free. So `OnHand` stays stored, and the ledger is its audit trail, kept equal to it in the same transaction.

## Consequences

- **No code may update or delete movements, and no test may clean up the table.** Tests that need a clean ledger use a fresh database.
- **Corrections are new rows.** W2-04 adjustments, and later shipments, write movements the same way.
- **Changing the trigger is a migration.** Removing it would be a visible, reviewed decision, not an accident.
- **The trigger and the composite foreign key are written in SQL in the migration.** EF Core's model does not show them. The entity configuration says so in a comment.

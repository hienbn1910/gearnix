# Glossary

Domain vocabulary for Gearnix. Use these exact terms in code, tests, issues, commits and docs.
Updated during `/grill-with-docs` sessions. Business rules behind each term: `Workflow.md` §7.

## Catalog

| Term | Meaning | Avoid saying |
|---|---|---|
| **Product** | A sellable item as customers see it (e.g. "Nova X 5G phone"). Has a name, brand, specs | item |
| **SKU** | A sellable variant of a product (e.g. "Nova X, 128GB, Black"). Prices and stock belong to SKUs | variant (in code) |
| **Category** | A group of products, at most 2 levels deep | |
| **Stock status** | What customers see for a SKU instead of a quantity, from the units available in all active warehouses together: `InStock` (> 5 available), `LowStock` (1–5), `OutOfStock` (0, also when no warehouse has the SKU) | stock level |
| **Slug** | The unique, URL-friendly name of a category or product (e.g. `dien-thoai-nova-x-5g`). Derived from the name once and never changed, so links keep working | URL name, permalink |
| **Active / Inactive** | An inactive product or SKU is hidden from the storefront and cannot be ordered. Catalog items are deactivated, never deleted | deleted, archived |
| **Specs** | A product's technical details (e.g. CPU, RAM), shown on the product page | properties |
| **Attributes** | What distinguishes one SKU of a product from another (e.g. storage, color) | options |
| **Min price** | The lowest price among a product's active SKUs; empty when it has none. Used to filter and sort products by price | starting price |
| **Storefront** | The public, customer-facing shop: category menu, product list and product page | shop page, frontend (when the admin app is not meant) |
| **Admin app** | The staff-facing web app where Admins manage the catalog and Warehouse staff manage stock and ship orders. Customers cannot use it | back office, dashboard, CMS |
| **Visible product** | A product the storefront shows: it is active and has at least one active SKU. Any other product is hidden, as if it did not exist | published, listed |
| **Category tree** | All categories as top-level categories with their sub-categories. Filtering by a top-level category includes its sub-categories | category menu (in code) |

## Inventory

| Term | Meaning | Avoid saying |
|---|---|---|
| **Warehouse** | A physical location holding stock, in a city. Warehouses are deactivated, never deleted | store, branch |
| **Warehouse code** | The short, unique name staff use for a warehouse (`HN01`, `HCM01`, `DN01`). Chosen when the warehouse is created and never changed, so the stock ledger stays readable | warehouse id (in UI text) |
| **Active / Inactive warehouse** | An inactive warehouse takes no new reservations and does not count toward stock status. Staff can still receive goods, adjust stock and ship orders already reserved there, so it can be emptied before it closes | closed, deleted |
| **Stock item** | The stock of one SKU in one warehouse. A SKU without a stock item in a warehouse has nothing there (`OnHand` and `Reserved` are 0). Created by the first goods receipt and never removed, even when empty, because the stock ledger refers to it | inventory row |
| **OnHand** | Units physically in the warehouse | quantity, stock |
| **Reserved** | Units promised to orders that are not shipped yet | held, locked |
| **Available** | `OnHand - Reserved`. Computed, never stored | free stock |
| **Low-stock item** | A stock item with 5 or fewer units available, 0 included, so staff can see which warehouse needs goods. Not the same as the `LowStock` stock status customers see, which counts all active warehouses together | low stock (alone, when one warehouse is meant) |
| **Stock overview** | The staff view of stock items: exact `OnHand`, `Reserved` and `Available` per SKU and warehouse | inventory list |
| **Reservation** | Stock held for one line of one order, in the warehouse that fulfils it. `Active` (unpaid order; counted in `Reserved`), `Committed` (paid; still counted, no longer released by expiry), `Released` (units given back), `Shipped` (units left the warehouse) | hold, lock |
| **Reserve / Release / Commit / Ship** | The four reservation operations (see `Workflow.md` §7.3) | |
| **Stock movement** | One row of the stock ledger: a change to `OnHand` (`Receipt`, `Shipment`, `Adjustment`), with who made it and the `OnHand` right after it | transaction (ambiguous with DB transactions) |
| **Stock ledger** | The append-only list of stock movements; its sum always equals `OnHand`. A movement is never changed or removed: a mistake is corrected by a new movement (an adjustment) | history, log |
| **Goods receipt** | Adding received units to **one** warehouse: one or more receipt lines, recorded together and identified by a receipt id. Creates one `Receipt` movement per line. Sending the same receipt twice adds the units twice | import |
| **Receipt line** | One SKU and the quantity of it received in a goods receipt. A SKU appears at most once per receipt | |
| **Adjustment** | An Admin correction of one existing stock item's `OnHand` by a positive or negative quantity, with a required reason (e.g. a stock count or damage). It never takes `OnHand` below `Reserved`. Units that never arrived through a goods receipt are not added by an adjustment | correction, edit |

## Ordering & payment

| Term | Meaning | Avoid saying |
|---|---|---|
| **Cart** | A signed-in customer's list of SKUs before checkout; one per customer, kept until checkout. Does not reserve stock and always shows current prices (no snapshot) | basket |
| **Cart line** | One SKU in a cart with its quantity. A SKU appears at most once per cart. A line whose SKU or product was deactivated after it was added stays in the cart, marked unavailable and left out of the total, until the customer removes it | cart item |
| **Checkout** | Turning the lines the customer confirmed from their cart into one order: their stock is reserved in a single warehouse, their prices are snapshotted, and they leave the cart. Repeating a checkout with the same idempotency key returns the same order | purchase |
| **Order** | Statuses: `PendingPayment`, `Paid`, `Shipped`, `Completed`, `Cancelled`, `Expired` | |
| **Order line** | One SKU in an order, with a price snapshot | order item |
| **Snapshot** | Price/name copied into an order line at checkout | |
| **Payment deadline** | `orders.ExpiresAt`; after it an unpaid order becomes `Expired` | timeout (in UI text) |
| **Expire** | What the expiry job does to an unpaid order past its payment deadline: the order becomes `Expired` and its reservations are released. Until then the order is only **overdue** and can still be paid by a payment already started, or cancelled | time out |
| **Ship (an order)** | What Warehouse staff do to a `Paid` order when it leaves the warehouse: the order becomes `Shipped` and its reservations ship, so `OnHand` and `Reserved` go down and the ledger gets one `Shipment` movement per order line | deliver, dispatch |
| **Complete (an order)** | What Warehouse staff do to a `Shipped` order once it was delivered (simulated): the order becomes `Completed`. No stock effect | close, finish |
| **Idempotency key** | Client-generated key that makes repeating a checkout safe | request id |
| **Payment** | One attempt to pay for an order; an order can have several. Statuses `Pending`, `Succeeded`, `Failed`, `RefundRequired`, `Refunded` | transaction |
| **Refund** | Returning the money of a `RefundRequired` payment through the gateway, done by the refund job; the payment is then `Refunded` | chargeback, return |
| **Webhook** | HTTP call from the (mock) payment gateway reporting a payment result | callback |
| **Mock gateway** | The simulated external payment provider (Dev/Demo only). It reports payment results to the shop only through webhooks | fake payment |
| **Settle** | Giving a payment its outcome; done once per payment. The mock gateway settles it first, as `Succeeded` or `Failed`; the shop settles its own payment only when it handles the webhook, as `Succeeded`, `Failed` or `RefundRequired` | complete, confirm |

## People

| Term | Meaning |
|---|---|
| **Customer** | Registered shopper; sees only their own data |
| **Warehouse staff** | Receives goods, ships orders (`WarehouseStaff` role) |
| **Admin** | Manages catalog, warehouses, adjustments |

## Security

| Term | Meaning |
|---|---|
| **IDOR** | Accessing another user's data by changing an id; prevented by ownership checks returning `404` |
| **CSRF header** | `X-CSRF: 1`, required on every state-changing request |

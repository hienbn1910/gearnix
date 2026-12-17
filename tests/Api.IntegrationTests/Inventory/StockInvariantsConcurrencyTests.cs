using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;

using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.IntegrationTests.Ordering;
using Gearnix.Api.IntegrationTests.Payment;

using static Gearnix.Api.IntegrationTests.Inventory.InventoryApi;
using static Gearnix.Api.IntegrationTests.Ordering.AdminOrdersApi;
using static Gearnix.Api.IntegrationTests.Ordering.CartApi;
using static Gearnix.Api.IntegrationTests.Ordering.OrdersApi;
using static Gearnix.Api.IntegrationTests.Payment.PaymentApi;

namespace Gearnix.Api.IntegrationTests.Inventory;

/// <summary>
/// C5 (Workflow.md §13.3): everything that changes stock, at the same moment and in random order, must leave every stock
/// item explained by its ledger and by its orders (issue #88).
/// </summary>
public sealed class StockInvariantsConcurrencyTests(PostgresFixture postgres)
{
    private const int Workers = 12;
    private const int StepsPerWorker = 40;

    /// <summary>Fixes what each worker tries; how the workers interleave still differs from run to run.</summary>
    private const int Seed = 20261217;

    [Fact]
    public async Task RandomMixOfStockOperations_EveryStockItemMatchesItsLedgerAndItsOrders()
    {
        await using var factory = NewDemoFactory(postgres);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var staff = NewStaff(factory);
        var (hanoi, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, 3);
        var danang = (await CreateWarehouseAsync(admin, city: "Đà Nẵng")).Id;
        using var run = new Run(factory, admin, staff, [hanoi, danang], skus);
        foreach (var warehouse in run.Warehouses)
        {
            foreach (var sku in skus)
            {
                await run.ReceiveAsync(warehouse, sku, 15);
            }
        }

        await Task.WhenAll(Enumerable.Range(0, Workers).Select(worker => run.WorkAsync(new Random(Seed + worker))));

        TestContext.Current.TestOutputHelper?.WriteLine(string.Join(", ", run.Succeeded));

        // Every kind of operation really took part; otherwise the checks below would prove less than they claim.
        Assert.Equal(
            ["adjust", "cancel", "checkout", "complete", "pay", "receive", "ship", "startPayment"], run.Succeeded.Keys.Order());
        Assert.Empty(await new StockLedger(postgres.ConnectionString).FindLedgerMismatchesAsync(run.Warehouses));
        var expected = await run.ExpectedStockAsync();
        foreach (var warehouse in run.Warehouses)
        {
            var items = (await GetOverviewAsync(admin, $"warehouseId={warehouse}")).Items;
            Assert.Equal(skus.Count, items.Count);
            foreach (var item in items)
            {
                Assert.InRange(item.Reserved, 0, item.OnHand);
                Assert.Equal(expected[(warehouse, item.SkuId)], (item.OnHand, item.Reserved));
            }
        }
    }

    private sealed record PlacedOrder(HttpClient Customer, Guid Id, decimal Total);

    /// <summary>One run of the mix. It remembers what the API confirmed, to compute the stock that must result.</summary>
    private sealed class Run(
        GearnixApiFactory factory, HttpClient admin, HttpClient staff, List<Guid> warehouses, List<Guid> skus) : IDisposable
    {
        private readonly ConcurrentDictionary<(Guid Warehouse, Guid Sku), int> _receivedAndAdjusted = new();
        private readonly ConcurrentQueue<PlacedOrder> _orders = new();
        private readonly ConcurrentQueue<HttpClient> _customers = new();

        public List<Guid> Warehouses => warehouses;

        /// <summary>How often each kind of operation succeeded.</summary>
        public ConcurrentDictionary<string, int> Succeeded { get; } = new();

        /// <summary>One worker's random steps, one after another; the workers run at the same time.</summary>
        public async Task WorkAsync(Random random)
        {
            var customer = NewCustomer(factory);
            _customers.Enqueue(customer);
            for (var step = 0; step < StepsPerWorker; step++)
            {
                // Any order of any worker, whatever its status: a wrong status must be refused, not change stock.
                var placed = _orders.ToArray();
                var order = placed.Length == 0 ? null : placed[random.Next(placed.Length)];
                var warehouse = warehouses[random.Next(warehouses.Count)];
                var sku = skus[random.Next(skus.Count)];
                var dice = random.Next(100);
                await (dice switch
                {
                    < 8 => ReceiveAsync(warehouse, sku, random.Next(1, 6)),
                    < 20 => AdjustAsync(warehouse, sku, random.Next(2) == 0 ? -random.Next(1, 5) : random.Next(1, 4)),
                    _ when order is null => CheckoutAsync(customer, random),
                    < 50 => CheckoutAsync(customer, random),
                    < 70 => PayAsync(order),
                    < 78 => ChangeOrderAsync("cancel", PostCancelAsync(order.Customer, order.Id)),
                    < 93 => ShipAsync(order, completeToo: random.Next(2) == 0),
                    _ => ChangeOrderAsync("complete", PostCompleteAsync(staff, order.Id)),
                });
            }
        }

        public async Task ReceiveAsync(Guid warehouse, Guid sku, int quantity)
        {
            await InventoryApi.ReceiveAsync(staff, warehouse, (sku, quantity)); // never refused
            Count("receive");
            _receivedAndAdjusted.AddOrUpdate((warehouse, sku), quantity, (_, sum) => sum + quantity);
        }

        /// <summary>OnHand and Reserved of every stock item, from the confirmed operations and the orders' statuses.</summary>
        public async Task<Dictionary<(Guid Warehouse, Guid Sku), (int OnHand, int Reserved)>> ExpectedStockAsync()
        {
            var stock = _receivedAndAdjusted.ToDictionary(item => item.Key, item => (OnHand: item.Value, Reserved: 0));
            foreach (var placed in _orders)
            {
                var order = await GetStaffOrderAsync(staff, placed.Id);
                foreach (var line in order.Lines)
                {
                    var key = (order.WarehouseId, line.SkuId);
                    var (onHand, reserved) = stock[key];
                    stock[key] = order.Status switch
                    {
                        "PendingPayment" or "Paid" => (onHand, reserved + line.Quantity),
                        "Shipped" or "Completed" => (onHand - line.Quantity, reserved),
                        _ => (onHand, reserved), // Cancelled
                    };
                }
            }

            return stock;
        }

        public void Dispose()
        {
            foreach (var customer in _customers)
            {
                customer.Dispose();
            }
        }

        private async Task AdjustAsync(Guid warehouse, Guid sku, int quantityDelta)
        {
            var response = await PostAdjustmentAsync(admin, sku, warehouse, quantityDelta);
            if (await SucceededAsync("adjust", response, HttpStatusCode.Created, "adjustment_below_reserved"))
            {
                _receivedAndAdjusted.AddOrUpdate((warehouse, sku), quantityDelta, (_, sum) => sum + quantityDelta);
            }
        }

        private async Task CheckoutAsync(HttpClient customer, Random random)
        {
            // One to three SKUs in random order, so orders with common SKUs could lock them in opposite orders.
            var items = skus.OrderBy(_ => random.Next()).Take(random.Next(1, skus.Count + 1))
                .Select(sku => (sku, random.Next(1, 4))).ToArray();
            var response = await PostCheckoutAsync(
                customer, CheckoutBody(random.Next(2) == 0 ? "Hà Nội" : "Đà Nẵng", items));
            if (await SucceededAsync(
                "checkout", response, HttpStatusCode.Created, "out_of_stock", "too_many_pending_orders"))
            {
                var order = await ReadOrderAsync(response, HttpStatusCode.Created);
                _orders.Enqueue(new PlacedOrder(customer, order.Id, order.Total));
            }
        }

        private async Task PayAsync(PlacedOrder order)
        {
            var started = await PostPaymentAsync(order.Customer, order.Id);
            if (!await SucceededAsync("startPayment", started, HttpStatusCode.Created, "invalid_status"))
            {
                return;
            }

            // The order may be paid or cancelled by another worker before this webhook arrives; it is accepted all the same.
            var payment = await started.Content.ReadFromJsonAsync<StartedPaymentBody>(Token)
                ?? throw new InvalidOperationException("Empty payment body.");
            var webhook = await WebhookApi.PostSignedAsync(
                factory, WebhookApi.Body(payment.PaymentId, order.Id, order.Total));
            await SucceededAsync("pay", webhook, HttpStatusCode.OK);
        }

        /// <summary>Few random picks hit a shipped order, so some shipments are completed by the same worker.</summary>
        private async Task ShipAsync(PlacedOrder order, bool completeToo)
        {
            if (await ChangeOrderAsync("ship", PostShipAsync(staff, order.Id)) && completeToo)
            {
                await ChangeOrderAsync("complete", PostCompleteAsync(staff, order.Id));
            }
        }

        private async Task<bool> ChangeOrderAsync(string operation, Task<HttpResponseMessage> request) =>
            await SucceededAsync(operation, await request, HttpStatusCode.OK, "invalid_status");

        /// <summary>
        /// Whether the operation succeeded. A refusal must be a <c>409</c> with one of <paramref name="allowedCodes"/>:
        /// anything else, such as a <c>500</c> after a deadlock, fails the test.
        /// </summary>
        private async Task<bool> SucceededAsync(
            string operation, HttpResponseMessage response, HttpStatusCode success, params string[] allowedCodes)
        {
            if (response.StatusCode == success)
            {
                Count(operation);
                return true;
            }

            var problem = await ProblemResponse.ReadAsync(response);
            Assert.True(
                problem.Status == HttpStatusCode.Conflict && allowedCodes.Contains(problem.Code),
                $"{operation}: unexpected {(int)problem.Status} {problem.Code}");
            return false;
        }

        private void Count(string operation) => Succeeded.AddOrUpdate(operation, 1, (_, count) => count + 1);
    }
}

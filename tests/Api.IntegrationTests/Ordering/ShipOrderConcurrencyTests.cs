using System.Net;

using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.IntegrationTests.Inventory;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;
using static Gearnix.Api.IntegrationTests.Ordering.AdminOrdersApi;
using static Gearnix.Api.IntegrationTests.Ordering.CartApi;
using static Gearnix.Api.IntegrationTests.Payment.PaymentApi;

namespace Gearnix.Api.IntegrationTests.Ordering;

/// <summary>Shipments at the same moment (Rule.md §9; issue #88).</summary>
public sealed class ShipOrderConcurrencyTests(PostgresFixture postgres)
{
    private const int Parallel = 20;

    [Fact]
    public async Task Ship_SameOrderByManyStaffAtOnce_ExactlyOneSucceedsAndUnitsLeaveOnce()
    {
        await using var factory = NewDemoFactory(postgres);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var staff = Enumerable.Range(0, Parallel).Select(_ => NewStaff(factory)).ToList();
        var (warehouse, sku) = await InventoryApi.NewStockedSkuAsync(admin, units: 50);
        // Keeps units reserved, so that shipping the other order twice would not fail, only show up in the numbers.
        await PlacePaidOrderAsync(factory, customer, (sku, 5));
        var order = await PlacePaidOrderAsync(factory, customer, (sku, 2));

        var responses = await Task.WhenAll(staff.Select(client => PostShipAsync(client, order.Id)));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        var refused = await Task.WhenAll(
            responses.Where(r => r.StatusCode != HttpStatusCode.OK).Select(ProblemResponse.ReadAsync));
        Assert.All(refused, p => Assert.Equal((HttpStatusCode.Conflict, "invalid_status"), (p.Status, p.Code)));
        Assert.Equal((48, 5), await InventoryApi.StockOfAsync(admin, warehouse, sku));
        Assert.Equal(
            ["Shipment", "Receipt"], (await InventoryApi.GetWholeLedgerAsync(admin, sku, warehouse)).Select(m => m.Type));
        staff.ForEach(client => client.Dispose());
    }
}

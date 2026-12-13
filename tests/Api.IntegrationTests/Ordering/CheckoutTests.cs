using System.Globalization;
using System.Net;
using System.Net.Http.Json;

using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.IntegrationTests.Inventory;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;
using static Gearnix.Api.IntegrationTests.Ordering.CartApi;
using static Gearnix.Api.IntegrationTests.Ordering.OrdersApi;

namespace Gearnix.Api.IntegrationTests.Ordering;

/// <summary>
/// POST /api/orders: one warehouse, current prices, idempotency key, pending-order limit (Workflow.md §7.4–§7.7, §8.1;
/// issue #68). Each test signs in as a new Customer and uses SKUs and warehouses of its own; only the test's own
/// warehouses hold its SKUs, so no other test's warehouse is ever a candidate.
/// </summary>
public sealed class CheckoutTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Checkout_EnoughStock_CreatesPendingOrderReservesStockAndEmptiesThoseCartLines()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var product = await CreateProductAsync(admin, (await CreateCategoryAsync(admin)).Id);
        var phone = await CreateSkuAsync(admin, product.Id, 1_500_000m);
        var cover = await CreateSkuAsync(admin, product.Id, 250_000m);
        var notOrdered = await CreateSkuAsync(admin, product.Id, 99_000m);
        var warehouse = await InventoryApi.CreateWarehouseAsync(admin);
        await InventoryApi.ReceiveAsync(admin, warehouse.Id, (phone.Id, 5), (cover.Id, 5), (notOrdered.Id, 5));
        await SetItemAsync(customer, phone.Id, 2);
        await SetItemAsync(customer, cover.Id, 1);
        await SetItemAsync(customer, notOrdered.Id, 1);

        var response = await PostCheckoutAsync(customer, CheckoutBody("Hà Nội", (phone.Id, 2), (cover.Id, 1)));
        var order = await ReadOrderAsync(response, HttpStatusCode.Created);

        Assert.Equal($"/api/orders/{order.Id}", response.Headers.Location?.OriginalString);
        Assert.Equal(("PendingPayment", 3_250_000m), (order.Status, order.Total));
        Assert.Matches(@"^GN-\d{8}-\d{6,}$", order.OrderNumber);
        // Dated in Vietnam time (UTC+7). Allowing serverNow minus one second keeps the check exact across midnight.
        Assert.Contains(order.OrderNumber[3..11], new[] { order.ServerNow, order.ServerNow.AddSeconds(-1) }
            .Select(time => time.ToOffset(TimeSpan.FromHours(7)).ToString("yyyyMMdd", CultureInfo.InvariantCulture)));
        Assert.InRange(order.ExpiresAt - order.ServerNow, TimeSpan.FromMinutes(15) - TimeSpan.FromSeconds(5),
            TimeSpan.FromMinutes(15));

        var stock = (await InventoryApi.GetOverviewAsync(admin, $"warehouseId={warehouse.Id}")).Items
            .ToDictionary(item => item.SkuId, item => (item.OnHand, item.Reserved));
        Assert.Equal((5, 2), stock[phone.Id]);
        Assert.Equal((5, 1), stock[cover.Id]);
        Assert.Equal((5, 0), stock[notOrdered.Id]);

        // Reserving changes no OnHand, so the ledger still holds only the receipt.
        Assert.Equal(["Receipt"], (await InventoryApi.GetWholeLedgerAsync(admin, phone.Id, warehouse.Id)).Select(m => m.Type));

        Assert.Equal([notOrdered.Id], (await GetCartAsync(customer)).Items.Select(line => line.SkuId));
    }

    [Fact]
    public async Task Checkout_UnknownOrInactiveSkus_Returns409SkuUnavailableAndStoresNothing()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var customerId = Guid.CreateVersion7();
        using var customer = factory.CreateApiClientAs(customerId, "Customer");
        var category = await CreateCategoryAsync(admin);
        var product = await CreateProductAsync(admin, category.Id);
        var orderable = await CreateSkuAsync(admin, product.Id, 1_000_000m);
        var inactiveSku = await CreateSkuAsync(admin, product.Id, 1_000_000m, isActive: false);
        var hiddenProduct = await CreateProductAsync(admin, category.Id, isActive: false);
        var skuOfInactiveProduct = await CreateSkuAsync(admin, hiddenProduct.Id, 1_000_000m);
        var unknown = Guid.CreateVersion7();
        var warehouse = await InventoryApi.CreateWarehouseAsync(admin);
        await InventoryApi.ReceiveAsync(admin, warehouse.Id, (orderable.Id, 5), (inactiveSku.Id, 5),
            (skuOfInactiveProduct.Id, 5));

        var problem = await ProblemResponse.ReadAsync(await PostCheckoutAsync(customer, CheckoutBody("Hà Nội",
            (orderable.Id, 1), (inactiveSku.Id, 1), (skuOfInactiveProduct.Id, 1), (unknown, 1))));

        Assert.Equal((HttpStatusCode.Conflict, "sku_unavailable"), (problem.Status, problem.Code));
        Assert.Equal(
            new[] { inactiveSku.Id, skuOfInactiveProduct.Id, unknown }.Order(),
            problem.Body.GetProperty("skuIds").EnumerateArray().Select(id => id.GetGuid()).Order());
        Assert.Equal(0, await CountOrdersAsync(postgres.ConnectionString, customerId));
        Assert.All((await InventoryApi.GetOverviewAsync(admin, $"warehouseId={warehouse.Id}")).Items,
            item => Assert.Equal(0, item.Reserved));
    }

    [Fact]
    public async Task Checkout_CatalogChangedAfterwards_OrderLinesKeepTheSnapshot()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var product = await CreateProductAsync(admin, (await CreateCategoryAsync(admin)).Id);
        var sku = await CreateSkuAsync(admin, product.Id, 2_490_000m);
        var warehouse = await InventoryApi.CreateWarehouseAsync(admin);
        await InventoryApi.ReceiveAsync(admin, warehouse.Id, (sku.Id, 5));

        var order = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku.Id, 3)));
        var skuChanged = await admin.PutAsJsonAsync($"/api/admin/products/{product.Id}/skus/{sku.Id}", new
        {
            skuCode = sku.SkuCode,
            variantName = "256GB - Trắng",
            price = 9_990_000m,
            attributes = new { storage = "256GB", color = "Trắng" },
            isActive = true,
        }, Token);
        var productRenamed = await admin.PutAsJsonAsync($"/api/admin/products/{product.Id}", new
        {
            categoryId = product.CategoryId,
            name = UniqueName("Tên mới"),
            brand = product.Brand,
            description = product.Description,
            specs = new { cpu = "N1" },
            isActive = true,
        }, Token);
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (skuChanged.StatusCode, productRenamed.StatusCode));

        Assert.Equal(7_470_000m, order.Total);
        var stored = await GetOrderAsync(customer, order.Id);
        Assert.Equal((7_470_000m, 7_470_000m), (stored.Subtotal, stored.Total));
        Assert.Equal(
            [new OrderDetailLineBody(sku.Id, sku.SkuCode, product.Name, sku.VariantName, 2_490_000m, 3, 7_470_000m)],
            stored.Lines);
    }

    [Fact]
    public async Task Checkout_WarehouseInTheShippingCity_IsPreferredOverAnEarlierCode()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var city = UniqueName("Thành phố");
        var sku = await NewSkuAsync(admin);
        var earlierCode = await WarehouseAsync(admin, "TA", "Nơi khác", (sku, 5));
        var inTheCity = await WarehouseAsync(admin, "TZ", city, (sku, 5));

        // The customer types the city in another case, with spaces around it: it still matches.
        await CheckoutAsync(customer, CheckoutBody($"  {city.ToUpperInvariant()} ", (sku, 2)));

        Assert.Equal(new Dictionary<Guid, int> { [earlierCode] = 0, [inTheCity] = 2 }, await ReservedAsync(admin, sku));
    }

    [Fact]
    public async Task Checkout_NoWarehouseInTheShippingCity_TakesTheFirstByCode()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var sku = await NewSkuAsync(admin);
        var later = await WarehouseAsync(admin, "TZ", "Nơi khác", (sku, 5));
        var earlier = await WarehouseAsync(admin, "TA", "Nơi khác", (sku, 5));

        await CheckoutAsync(customer, CheckoutBody(UniqueName("Thành phố"), (sku, 2)));

        Assert.Equal(new Dictionary<Guid, int> { [earlier] = 2, [later] = 0 }, await ReservedAsync(admin, sku));
    }

    [Fact]
    public async Task Checkout_PreferredWarehouseShort_UsesTheNextOneForTheWholeOrder()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var city = UniqueName("Thành phố");
        var first = await NewSkuAsync(admin);
        var second = await NewSkuAsync(admin);
        var preferred = await WarehouseAsync(admin, "TA", city, (first, 5), (second, 1));
        var next = await WarehouseAsync(admin, "TZ", "Nơi khác", (first, 5), (second, 5));

        await CheckoutAsync(customer, CheckoutBody(city, (first, 1), (second, 2)));

        Assert.Equal(new Dictionary<Guid, int> { [preferred] = 0, [next] = 1 }, await ReservedAsync(admin, first));
        Assert.Equal(new Dictionary<Guid, int> { [preferred] = 0, [next] = 2 }, await ReservedAsync(admin, second));
    }

    [Fact]
    public async Task Checkout_EachWarehouseHasOnlyPartOfTheOrder_Returns409OutOfStockWithoutSplitting()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var customerId = Guid.CreateVersion7();
        using var customer = factory.CreateApiClientAs(customerId, "Customer");
        var city = UniqueName("Thành phố");
        var a = await NewSkuAsync(admin);
        var b = await NewSkuAsync(admin);
        var preferred = await WarehouseAsync(admin, "TA", city, (a, 5), (b, 1));
        var other = await WarehouseAsync(admin, "TZ", "Nơi khác", (a, 1), (b, 5));

        var problem = await ProblemResponse.ReadAsync(
            await PostCheckoutAsync(customer, CheckoutBody(city, (a, 2), (b, 2))));

        Assert.Equal((HttpStatusCode.Conflict, "out_of_stock"), (problem.Status, problem.Code));
        // Each warehouse was short of one SKU, so both are reported, once each.
        Assert.Equal(new[] { a, b }.Order(), ShortSkuIds(problem).Order());
        Assert.Equal(0, await CountOrdersAsync(postgres.ConnectionString, customerId));
        Assert.Equal(new Dictionary<Guid, int> { [preferred] = 0, [other] = 0 }, await ReservedAsync(admin, a));
        Assert.Equal(new Dictionary<Guid, int> { [preferred] = 0, [other] = 0 }, await ReservedAsync(admin, b));
    }

    [Fact]
    public async Task Checkout_OnlyAnInactiveWarehouseHasStock_Returns409OutOfStockWithEverySku()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var stocked = await NewSkuAsync(admin);
        var neverReceived = await NewSkuAsync(admin);
        var inactive = await InventoryApi.CreateWarehouseAsync(admin, isActive: false);
        await InventoryApi.ReceiveAsync(admin, inactive.Id, (stocked, 5));

        var problems = new[]
        {
            await ProblemResponse.ReadAsync(await PostCheckoutAsync(customer, CheckoutBody("Hà Nội", (stocked, 1)))),
            await ProblemResponse.ReadAsync(await PostCheckoutAsync(customer,
                CheckoutBody("Hà Nội", (stocked, 1), (neverReceived, 1)))),
        };

        Assert.All(problems, p => Assert.Equal((HttpStatusCode.Conflict, "out_of_stock"), (p.Status, p.Code)));
        Assert.Equal([stocked], ShortSkuIds(problems[0]));
        Assert.Equal(new[] { stocked, neverReceived }.Order(), ShortSkuIds(problems[1]).Order());
        Assert.Equal(new Dictionary<Guid, int> { [inactive.Id] = 0 }, await ReservedAsync(admin, stocked));
    }

    [Fact]
    public async Task Checkout_InactiveWarehouseInTheCityWithTheEarliestCode_IsSkipped()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var city = UniqueName("Thành phố");
        var sku = await NewSkuAsync(admin);
        var inactive = await InventoryApi.CreateWarehouseAsync(
            admin, code: "TA" + InventoryApi.UniqueWarehouseCode()[..8], city: city, isActive: false);
        await InventoryApi.ReceiveAsync(admin, inactive.Id, (sku, 5));
        var active = await WarehouseAsync(admin, "TZ", "Nơi khác", (sku, 5));

        await CheckoutAsync(customer, CheckoutBody(city, (sku, 2)));

        Assert.Equal(new Dictionary<Guid, int> { [inactive.Id] = 0, [active] = 2 }, await ReservedAsync(admin, sku));
    }

    private static IEnumerable<Guid> ShortSkuIds(ProblemResponse problem) =>
        problem.Body.GetProperty("skuIds").EnumerateArray().Select(id => id.GetGuid());

    /// <summary>A new orderable SKU of a product of its own, at 1,000,000.</summary>
    private static async Task<Guid> NewSkuAsync(HttpClient admin)
    {
        var product = await CreateProductAsync(admin, (await CreateCategoryAsync(admin)).Id);
        return (await CreateSkuAsync(admin, product.Id, 1_000_000m)).Id;
    }

    /// <summary>
    /// A new active warehouse whose code starts with <paramref name="codePrefix"/> (so tests decide the code order), in
    /// <paramref name="city"/>, holding the given units.
    /// </summary>
    private static async Task<Guid> WarehouseAsync(
        HttpClient admin, string codePrefix, string city, params (Guid SkuId, int Quantity)[] stock)
    {
        var code = codePrefix + InventoryApi.UniqueWarehouseCode()[..8];
        var warehouse = await InventoryApi.CreateWarehouseAsync(admin, code: code, city: city);
        await InventoryApi.ReceiveAsync(admin, warehouse.Id, stock);
        return warehouse.Id;
    }

    /// <summary>Reserved units of the SKU in every warehouse that holds it.</summary>
    private static async Task<Dictionary<Guid, int>> ReservedAsync(HttpClient admin, Guid skuId) =>
        (await InventoryApi.GetOverviewAsync(admin, $"skuId={skuId}")).Items
            .ToDictionary(item => item.WarehouseId, item => item.Reserved);
}

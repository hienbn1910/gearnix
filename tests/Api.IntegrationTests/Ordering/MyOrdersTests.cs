using System.Net;
using System.Net.Http.Json;

using Gearnix.Api.IntegrationTests.Catalog;
using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.IntegrationTests.Inventory;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;
using static Gearnix.Api.IntegrationTests.Ordering.CartApi;
using static Gearnix.Api.IntegrationTests.Ordering.OrdersApi;

namespace Gearnix.Api.IntegrationTests.Ordering;

/// <summary>
/// GET /api/orders and GET /api/orders/{id}: a Customer reads only their own orders; anyone else's order is a 404
/// (Workflow.md §9, problem P5; issue #71). Orders are placed through the real checkout endpoint.
/// </summary>
public sealed class MyOrdersTests(PostgresFixture postgres)
{
    [Fact]
    public async Task GetOrder_OwnOrder_ReturnsTheCheckoutSnapshotAndShippingDetails()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var productName = UniqueName("Điện thoại");
        var product = await CreateProductAsync(admin, (await CreateCategoryAsync(admin)).Id, productName);
        var phone = await CreateSkuAsync(admin, product.Id, 1_500_000m);
        var spare = await CreateSkuAsync(admin, product.Id, 250_000m);
        var warehouse = await InventoryApi.CreateWarehouseAsync(admin);
        await InventoryApi.ReceiveAsync(admin, warehouse.Id, (phone.Id, 5), (spare.Id, 5));
        var created = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (phone.Id, 2), (spare.Id, 1)));

        var order = await GetOrderAsync(customer, created.Id);

        Assert.Equal((created.Id, created.OrderNumber, "PendingPayment"), (order.Id, order.OrderNumber, order.Status));
        Assert.Equal((3_250_000m, 3_250_000m), (order.Subtotal, order.Total));
        Assert.Equal(created.ExpiresAt, order.ExpiresAt);
        Assert.InRange(order.ExpiresAt - order.CreatedAt, TimeSpan.FromMinutes(15) - TimeSpan.FromSeconds(1),
            TimeSpan.FromMinutes(15) + TimeSpan.FromSeconds(1));
        Assert.True(order.ServerNow >= order.CreatedAt, $"{order.ServerNow} < {order.CreatedAt}");
        Assert.Equal(("Nguyễn Văn An", "0901234567", "12 Phố Huế, Hai Bà Trưng", "Hà Nội"),
            (order.ShippingName, order.ShippingPhone, order.ShippingAddress, order.ShippingCity));
        Assert.Equivalent(new[]
        {
            new OrderDetailLineBody(phone.Id, phone.SkuCode, productName, "128GB - Đen", 1_500_000m, 2, 3_000_000m),
            new OrderDetailLineBody(spare.Id, spare.SkuCode, productName, "128GB - Đen", 250_000m, 1, 250_000m),
        }, order.Lines, strict: true);
    }

    [Fact]
    public async Task GetOrder_AnotherCustomersOrder_Returns404ExactlyLikeAnOrderThatDoesNotExist()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var owner = NewCustomer(factory);
        using var other = NewCustomer(factory);
        var orderId = await PlaceOrderAsync(admin, owner);

        var notYours = await ProblemResponse.ReadAsync(await other.GetAsync(OrderUrl(orderId), Token));
        var notThere = await ProblemResponse.ReadAsync(await other.GetAsync(OrderUrl(Guid.CreateVersion7()), Token));

        Assert.Equal((HttpStatusCode.NotFound, "not_found"), (notYours.Status, notYours.Code));
        Assert.Equal(WithoutTraceId(notThere), WithoutTraceId(notYours));
        Assert.Equal(orderId, (await GetOrderAsync(owner, orderId)).Id); // still there for its owner
    }

    [Theory]
    [InlineData("not-a-guid")]
    [InlineData("123")]
    public async Task GetOrder_MalformedId_Returns404NotFound(string id)
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var customer = NewCustomer(factory);

        var problem = await ProblemResponse.ReadAsync(await customer.GetAsync($"{OrdersUrl}/{id}", Token));

        Assert.Equal((HttpStatusCode.NotFound, "not_found"), (problem.Status, problem.Code));
    }

    [Fact]
    public async Task GetOrder_Lines_AreSortedByProductNameThenVariantName()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var category = (await CreateCategoryAsync(admin)).Id;
        var stem = Guid.CreateVersion7().ToString("N");
        var laptop = await CreateProductAsync(admin, category, $"B laptop {stem}");
        var bag = await CreateProductAsync(admin, category, $"A túi {stem}");
        var laptopWhite = await CreateSkuAsync(admin, laptop.Id, 20_000_000m);
        await RenameVariantAsync(admin, laptop.Id, laptopWhite, "512GB - Bạc");
        var laptopBlack = await CreateSkuAsync(admin, laptop.Id, 18_000_000m);
        var bagSku = await CreateSkuAsync(admin, bag.Id, 300_000m);
        var warehouse = await InventoryApi.CreateWarehouseAsync(admin);
        await InventoryApi.ReceiveAsync(admin, warehouse.Id, (laptopWhite.Id, 1), (laptopBlack.Id, 1), (bagSku.Id, 1));
        var created = await CheckoutAsync(customer,
            CheckoutBody("Hà Nội", (laptopWhite.Id, 1), (laptopBlack.Id, 1), (bagSku.Id, 1)));

        var order = await GetOrderAsync(customer, created.Id);

        Assert.Equal([bagSku.Id, laptopBlack.Id, laptopWhite.Id], order.Lines.Select(line => line.SkuId));
    }

    /// <summary>Places a one-line order for <paramref name="customer"/> with a new SKU and warehouse; returns its id.</summary>
    private static async Task<Guid> PlaceOrderAsync(HttpClient admin, HttpClient customer, decimal price = 1_000_000m)
    {
        var product = await CreateProductAsync(admin, (await CreateCategoryAsync(admin)).Id);
        var sku = await CreateSkuAsync(admin, product.Id, price);
        var warehouse = await InventoryApi.CreateWarehouseAsync(admin);
        await InventoryApi.ReceiveAsync(admin, warehouse.Id, (sku.Id, 5));
        return (await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku.Id, 1)))).Id;
    }

    private static async Task RenameVariantAsync(HttpClient admin, Guid productId, SkuBody sku, string variantName)
    {
        var response = await admin.PutAsJsonAsync($"/api/admin/products/{productId}/skus/{sku.Id}", new
        {
            skuCode = sku.SkuCode,
            variantName,
            price = sku.Price,
            attributes = new { storage = "512GB", color = "Bạc" },
            isActive = true,
        }, Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    /// <summary>The problem body without traceId, which differs on every request.</summary>
    private static string WithoutTraceId(ProblemResponse problem) => string.Join(",",
        problem.Body.EnumerateObject().Where(p => p.Name != "traceId").Select(p => $"{p.Name}={p.Value.GetRawText()}"));
}

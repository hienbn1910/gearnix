using System.Net;
using System.Net.Http.Json;

using Gearnix.Api.IntegrationTests.Catalog;
using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.IntegrationTests.Inventory;

using Npgsql;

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

    [Fact]
    public async Task ListOrders_ShowsOnlyOwnOrdersNewestFirstWithLineCounts()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        using var other = NewCustomer(factory);
        var product = await CreateProductAsync(admin, (await CreateCategoryAsync(admin)).Id);
        var phone = await CreateSkuAsync(admin, product.Id, 1_000_000m);
        var cover = await CreateSkuAsync(admin, product.Id, 100_000m);
        var warehouse = await InventoryApi.CreateWarehouseAsync(admin);
        await InventoryApi.ReceiveAsync(admin, warehouse.Id, (phone.Id, 10), (cover.Id, 10));
        var first = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (phone.Id, 1)));
        var second = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (phone.Id, 2), (cover.Id, 3)));
        await CheckoutAsync(other, CheckoutBody("Hà Nội", (phone.Id, 1)));

        var page = await ListOrdersAsync(customer);

        Assert.Equal((1, 20, 2), (page.Page, page.PageSize, page.TotalCount));
        Assert.Equal(
            [
                (second.Id, second.OrderNumber, "PendingPayment", 2_300_000m, 2, second.ExpiresAt),
                (first.Id, first.OrderNumber, "PendingPayment", 1_000_000m, 1, first.ExpiresAt),
            ],
            page.Items.Select(o => (o.Id, o.OrderNumber, o.Status, o.Total, o.ItemCount, o.ExpiresAt)));
        Assert.True(page.Items[0].CreatedAt >= page.Items[1].CreatedAt);
    }

    [Fact]
    public async Task ListOrders_NoOrders_ReturnsAnEmptyPage()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var customer = NewCustomer(factory);

        var page = await ListOrdersAsync(customer);

        Assert.Equal((0, 0), (page.Items.Count, page.TotalCount));
    }

    [Fact]
    public async Task ListOrders_SmallPages_SplitTheOrdersWithoutGapsOrRepeats()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var oldest = await PlaceOrderAsync(admin, customer);
        var middle = await PlaceOrderAsync(admin, customer);
        var newest = await PlaceOrderAsync(admin, customer);

        var firstPage = await ListOrdersAsync(customer, "page=1&pageSize=2");
        var secondPage = await ListOrdersAsync(customer, "page=2&pageSize=2");

        Assert.Equal((2, 3), (firstPage.PageSize, firstPage.TotalCount));
        Assert.Equal([newest, middle], firstPage.Items.Select(o => o.Id));
        Assert.Equal((2, 3), (secondPage.Page, secondPage.TotalCount));
        Assert.Equal([oldest], secondPage.Items.Select(o => o.Id));
    }

    [Theory]
    [InlineData("page=0", "page")]
    [InlineData("pageSize=0", "pageSize")]
    [InlineData("pageSize=101", "pageSize")]
    [InlineData("page=10001", "page")]
    public async Task ListOrders_InvalidPaging_Returns400WithFieldError(string query, string field)
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var customer = NewCustomer(factory);

        var problem = await ProblemResponse.ReadAsync(await customer.GetAsync($"{OrdersUrl}?{query}", Token));

        Assert.Equal((HttpStatusCode.BadRequest, "validation_failed"), (problem.Status, problem.Code));
        Assert.True(problem.Body.GetProperty("errors").TryGetProperty(field, out _), problem.RawBody);
    }

    [Fact]
    public async Task Orders_Responses_CarryOnlyTheDocumentedFields()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var orderId = await PlaceOrderAsync(admin, customer);

        var detail = await ReadJsonAsync(await customer.GetAsync(OrderUrl(orderId), Token));
        var entry = (await ReadJsonAsync(await customer.GetAsync(OrdersUrl, Token))).GetProperty("items")[0];

        // No warehouse, idempotency key, request hash or customer id (issue #71).
        Assert.Equal(
            ["createdAt", "expiresAt", "id", "lines", "orderNumber", "serverNow", "shippingAddress", "shippingCity",
                "shippingName", "shippingPhone", "status", "subtotal", "total"],
            PropertyNames(detail).Order());
        Assert.Equal(
            ["lineTotal", "productName", "quantity", "skuCode", "skuId", "unitPrice", "variantName"],
            PropertyNames(detail.GetProperty("lines")[0]).Order());
        Assert.Equal(["createdAt", "expiresAt", "id", "itemCount", "orderNumber", "status", "total"],
            PropertyNames(entry).Order());
    }

    [Fact]
    public async Task Orders_PendingOrderPastItsDeadline_StaysPendingPaymentUntilTheExpiryJobRuns()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var orderId = await PlaceOrderAsync(admin, customer);
        await MoveDeadlineIntoThePastAsync(orderId);

        var detail = await GetOrderAsync(customer, orderId);
        var list = await ListOrdersAsync(customer);

        Assert.True(detail.ExpiresAt < detail.ServerNow);
        Assert.Equal(("PendingPayment", "PendingPayment"), (detail.Status, list.Items.Single().Status));
    }

    public static TheoryData<string> OrderUrls() => new() { OrdersUrl, OrderUrl(Guid.CreateVersion7()) };

    [Theory]
    [MemberData(nameof(OrderUrls))]
    public async Task Orders_Anonymous_Returns401(string url)
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var visitor = factory.CreateApiClient();

        var response = await visitor.GetAsync(url, Token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("WarehouseStaff")]
    [InlineData("Admin")]
    public async Task Orders_StaffAndAdmin_Get403EvenForTheirOwnUserId(string role)
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var customerId = Guid.CreateVersion7();
        using var customer = factory.CreateApiClientAs(customerId, "Customer");
        var orderId = await PlaceOrderAsync(admin, customer);
        using var staff = factory.CreateApiClientAs(customerId, role); // same user id, staff role

        var list = await staff.GetAsync(OrdersUrl, Token);
        var detail = await staff.GetAsync(OrderUrl(orderId), Token);

        Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.Forbidden), (list.StatusCode, detail.StatusCode));
    }

    /// <summary>Places a one-line order for <paramref name="customer"/> with a new SKU and warehouse; returns its id.</summary>
    private static async Task<Guid> PlaceOrderAsync(HttpClient admin, HttpClient customer)
    {
        var product = await CreateProductAsync(admin, (await CreateCategoryAsync(admin)).Id);
        var sku = await CreateSkuAsync(admin, product.Id, 1_000_000m);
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

    /// <summary>
    /// Sets the payment deadline before the order's creation, as if the customer waited too long. No endpoint can do
    /// that, and the expiry job (W4-03) does not exist yet.
    /// </summary>
    private async Task MoveDeadlineIntoThePastAsync(Guid orderId)
    {
        await using var connection = new NpgsqlConnection(postgres.ConnectionString);
        await connection.OpenAsync(Token);
        await using var command = new NpgsqlCommand(
            "UPDATE orders SET expires_at = created_at - interval '1 second' WHERE id = @id", connection);
        command.Parameters.AddWithValue("id", orderId);
        Assert.Equal(1, await command.ExecuteNonQueryAsync(Token));
    }

    /// <summary>The problem body without traceId, which differs on every request.</summary>
    private static string WithoutTraceId(ProblemResponse problem) => string.Join(",",
        problem.Body.EnumerateObject().Where(p => p.Name != "traceId").Select(p => $"{p.Name}={p.Value.GetRawText()}"));
}

using System.Net;
using System.Net.Http.Json;

using Gearnix.Api.IntegrationTests.Catalog;
using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.IntegrationTests.Inventory;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;
using static Gearnix.Api.IntegrationTests.Ordering.CartApi;

namespace Gearnix.Api.IntegrationTests.Ordering;

/// <summary>
/// GET /api/cart, PUT and DELETE /api/cart/items/{skuId}: one cart per Customer, current prices, no reservation
/// (Workflow.md §7.6, §9; issue #58). Each test signs in as a new Customer and uses SKUs of its own.
/// </summary>
public sealed class CartTests(PostgresFixture postgres)
{
    [Fact]
    public async Task GetCart_NoCartYet_ReturnsEmptyCartWithZeroTotal()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        var customerId = Guid.CreateVersion7();
        using var customer = factory.CreateApiClientAs(customerId, "Customer");

        var cart = await GetCartAsync(customer);

        Assert.Empty(cart.Items);
        Assert.Equal(0m, cart.Total);
        Assert.Equal(0, await CountCartsAsync(postgres.ConnectionString, customerId)); // reading never creates a cart
    }

    [Fact]
    public async Task CartEndpoints_Anonymous_Return401()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var visitor = factory.CreateApiClient();

        var responses = new[]
        {
            await visitor.GetAsync(CartUrl, Token),
            await PutItemAsync(visitor, Guid.CreateVersion7(), 1),
            await visitor.DeleteAsync(ItemUrl(Guid.CreateVersion7()), Token),
        };

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode));
    }

    [Fact]
    public async Task PutItem_ActiveSku_AddsLineWithCurrentPriceAndStockStatus()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var product = await CreateProductAsync(admin, (await CreateCategoryAsync(admin)).Id);
        var sku = await CreateSkuAsync(admin, product.Id, 5_000_000m);
        await InventoryApi.ReceiveAsync(admin, (await InventoryApi.CreateWarehouseAsync(admin)).Id, (sku.Id, 3));

        var returned = await SetItemAsync(customer, sku.Id, 2);
        var cart = await GetCartAsync(customer);

        var expected = new CartLineBody(
            sku.Id, sku.SkuCode, product.Name, sku.VariantName, product.Slug, 5_000_000m, 2, 10_000_000m, true,
            "LowStock");
        Assert.Equal([expected], cart.Items);
        Assert.Equal(10_000_000m, cart.Total);
        Assert.Equal(cart, returned, CartComparer.Instance);
    }

    [Fact]
    public async Task PutItem_SameSkuAgain_ReplacesTheQuantityInsteadOfAddingToIt()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var (_, sku) = await NewSkuAsync(admin, 1_000_000m);

        await SetItemAsync(customer, sku.Id, 2);
        await SetItemAsync(customer, sku.Id, 4);
        var cart = await SetItemAsync(customer, sku.Id, 4); // the same request twice changes nothing

        Assert.Equal(4, Assert.Single(cart.Items).Quantity);
        Assert.Equal(4_000_000m, cart.Total);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public async Task PutItem_QuantityAtTheLimits_IsAccepted(int quantity)
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var (_, sku) = await NewSkuAsync(admin, 1_000_000m);

        var cart = await SetItemAsync(customer, sku.Id, quantity);

        Assert.Equal(quantity, Assert.Single(cart.Items).Quantity);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    [InlineData(-1)]
    public async Task PutItem_QuantityOutside1To5_Returns400ValidationFailed(int quantity)
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var (_, sku) = await NewSkuAsync(admin, 1_000_000m);

        var problem = await ProblemResponse.ReadAsync(await PutItemAsync(customer, sku.Id, quantity));

        Assert.Equal((HttpStatusCode.BadRequest, "validation_failed"), (problem.Status, problem.Code));
        Assert.Empty((await GetCartAsync(customer)).Items);
    }

    [Fact]
    public async Task PutItem_NoBody_Returns400ValidationFailed()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var (_, sku) = await NewSkuAsync(admin, 1_000_000m);

        var problem = await ProblemResponse.ReadAsync(await customer.PutAsync(ItemUrl(sku.Id),
            new StringContent("", System.Text.Encoding.UTF8, "application/json"), Token));

        Assert.Equal((HttpStatusCode.BadRequest, "validation_failed"), (problem.Status, problem.Code));
    }

    [Fact]
    public async Task PutItem_UnknownSku_Returns404()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var customer = NewCustomer(factory);

        var problem = await ProblemResponse.ReadAsync(await PutItemAsync(customer, Guid.CreateVersion7(), 1));

        Assert.Equal((HttpStatusCode.NotFound, "not_found"), (problem.Status, problem.Code));
    }

    [Fact]
    public async Task PutItem_InactiveSku_Returns404()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var product = await CreateProductAsync(admin, (await CreateCategoryAsync(admin)).Id);
        await CreateSkuAsync(admin, product.Id, 1_000_000m); // keeps the product visible
        var inactive = await CreateSkuAsync(admin, product.Id, 2_000_000m, isActive: false);

        var response = await PutItemAsync(customer, inactive.Id, 1);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty((await GetCartAsync(customer)).Items);
    }

    [Fact]
    public async Task PutItem_SkuOfInactiveProduct_Returns404()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var product = await CreateProductAsync(admin, (await CreateCategoryAsync(admin)).Id, isActive: false);
        var sku = await CreateSkuAsync(admin, product.Id, 1_000_000m);

        var response = await PutItemAsync(customer, sku.Id, 1);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task PutItem_SkuWithMoreThan5Available_IsShownInStock()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var (_, sku) = await NewSkuAsync(admin, 1_000_000m);
        await InventoryApi.ReceiveAsync(admin, (await InventoryApi.CreateWarehouseAsync(admin)).Id, (sku.Id, 6));

        var cart = await SetItemAsync(customer, sku.Id, 1);

        Assert.Equal("InStock", Assert.Single(cart.Items).StockStatus);
    }

    [Fact]
    public async Task PutItem_SkuWithNoStock_IsAddedAndShownOutOfStock()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var (_, sku) = await NewSkuAsync(admin, 1_000_000m); // no goods received

        var cart = await SetItemAsync(customer, sku.Id, 1);

        var line = Assert.Single(cart.Items);
        Assert.Equal(("OutOfStock", 1_000_000m), (line.StockStatus, cart.Total));
    }

    [Fact]
    public async Task GetCart_PriceChangedAfterAdding_ShowsTheCurrentPrice()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var (product, sku) = await NewSkuAsync(admin, 1_000_000m);
        await SetItemAsync(customer, sku.Id, 3);

        var repriced = await admin.PutAsJsonAsync($"/api/admin/products/{product.Id}/skus/{sku.Id}",
            SkuRequest(sku.SkuCode, 1_250_000m), Token);
        Assert.Equal(HttpStatusCode.OK, repriced.StatusCode);
        var cart = await GetCartAsync(customer);

        var line = Assert.Single(cart.Items);
        Assert.Equal((1_250_000m, 3_750_000m, 3_750_000m), (line.UnitPrice!.Value, line.LineTotal!.Value, cart.Total));
    }

    [Fact]
    public async Task GetCart_SeveralLines_SortsByProductNameThenSkuCodeAndSumsTheTotal()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var categoryId = (await CreateCategoryAsync(admin)).Id;
        var suffix = Guid.CreateVersion7().ToString("N");
        var bravo = await CreateProductAsync(admin, categoryId, $"Bravo {suffix}");
        var alpha = await CreateProductAsync(admin, categoryId, $"Alpha {suffix}");
        var bravoSku = await CreateSkuAsync(admin, bravo.Id, 300_000m);
        var alphaB = await CreateSkuAsync(admin, alpha.Id, 200_000m, skuCode: $"B-{suffix}"[..30].ToUpperInvariant());
        var alphaA = await CreateSkuAsync(admin, alpha.Id, 100_000m, skuCode: $"A-{suffix}"[..30].ToUpperInvariant());

        await SetItemAsync(customer, bravoSku.Id, 1);
        await SetItemAsync(customer, alphaB.Id, 2);
        var cart = await SetItemAsync(customer, alphaA.Id, 5);

        Assert.Equal([alphaA.Id, alphaB.Id, bravoSku.Id], cart.Items.Select(i => i.SkuId));
        Assert.Equal(1_200_000m, cart.Total); // 100,000 × 5 + 200,000 × 2 + 300,000 × 1
    }

    [Fact]
    public async Task GetCart_Items_ExposeExactlyTheDocumentedProperties()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var (_, sku) = await NewSkuAsync(admin, 1_000_000m);
        await SetItemAsync(customer, sku.Id, 1);

        var json = await ReadJsonAsync(await customer.GetAsync(CartUrl, Token));

        Assert.Equal(["items", "total"], PropertyNames(json).Order());
        Assert.Equal(
            ["isAvailable", "lineTotal", "productName", "productSlug", "quantity", "skuCode", "skuId", "stockStatus",
             "unitPrice", "variantName"],
            PropertyNames(json.GetProperty("items")[0]).Order());
    }

    [Fact]
    public async Task PutAndRemoveItem_WithoutCsrfHeader_Return403CsrfHeaderMissing()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (_, sku) = await NewSkuAsync(admin, 1_000_000m);
        using var client = factory.CreateClient(); // no CSRF header
        client.DefaultRequestHeaders.Add(TestAuthHandler.HeaderName, $"{Guid.CreateVersion7()};Customer");

        var problems = new[]
        {
            await ProblemResponse.ReadAsync(await PutItemAsync(client, sku.Id, 1)),
            await ProblemResponse.ReadAsync(await client.DeleteAsync(ItemUrl(sku.Id), Token)),
        };

        Assert.All(problems,
            problem => Assert.Equal((HttpStatusCode.Forbidden, "csrf_header_missing"), (problem.Status, problem.Code)));
    }

    [Fact]
    public async Task RemoveItem_LineInCart_RemovesOnlyThatLine()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var (_, kept) = await NewSkuAsync(admin, 1_000_000m);
        var (_, removed) = await NewSkuAsync(admin, 2_000_000m);
        await SetItemAsync(customer, kept.Id, 1);
        await SetItemAsync(customer, removed.Id, 1);

        var returned = await RemoveItemAsync(customer, removed.Id);
        var cart = await GetCartAsync(customer);

        Assert.Equal([kept.Id], cart.Items.Select(i => i.SkuId));
        Assert.Equal(1_000_000m, cart.Total);
        Assert.Equal(cart, returned, CartComparer.Instance);
    }

    [Fact]
    public async Task RemoveItem_LineNotInCart_Returns200WithTheCartUnchanged()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var (_, sku) = await NewSkuAsync(admin, 1_000_000m);
        await SetItemAsync(customer, sku.Id, 2);

        var cart = await RemoveItemAsync(customer, Guid.CreateVersion7());

        Assert.Equal([(sku.Id, 2)], cart.Items.Select(i => (i.SkuId, i.Quantity)));
    }

    [Fact]
    public async Task RemoveItem_NoCartYet_Returns200WithEmptyCart()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var customer = NewCustomer(factory);

        var cart = await RemoveItemAsync(customer, Guid.CreateVersion7());

        Assert.Empty(cart.Items);
    }

    [Fact]
    public async Task CartEndpoints_TwoCustomers_EachSeesAndChangesOnlyTheirOwnCart()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var alice = NewCustomer(factory);
        using var bob = NewCustomer(factory);
        var (_, shared) = await NewSkuAsync(admin, 1_000_000m);
        var (_, bobsOnly) = await NewSkuAsync(admin, 2_000_000m);

        await SetItemAsync(alice, shared.Id, 1);
        await SetItemAsync(bob, shared.Id, 3);
        await SetItemAsync(bob, bobsOnly.Id, 1);
        await RemoveItemAsync(alice, shared.Id); // removes only Alice's line

        Assert.Empty((await GetCartAsync(alice)).Items);
        Assert.Equal(
            new[] { (shared.Id, 3), (bobsOnly.Id, 1) }.Order(),
            (await GetCartAsync(bob)).Items.Select(i => (i.SkuId, i.Quantity)).Order());
    }

    [Fact]
    public async Task GetCart_SkuDeactivatedAfterAdding_KeepsLineMarkedUnavailableAndLeavesItOutOfTheTotal()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var product = await CreateProductAsync(admin, (await CreateCategoryAsync(admin)).Id);
        var kept = await CreateSkuAsync(admin, product.Id, 1_000_000m);
        var gone = await CreateSkuAsync(admin, product.Id, 3_000_000m);
        await SetItemAsync(customer, kept.Id, 1);
        await SetItemAsync(customer, gone.Id, 2);

        var deactivated = await admin.PutAsJsonAsync($"/api/admin/products/{product.Id}/skus/{gone.Id}",
            SkuRequest(gone.SkuCode, 3_000_000m, isActive: false), Token);
        Assert.Equal(HttpStatusCode.OK, deactivated.StatusCode);
        var cart = await GetCartAsync(customer);

        var line = Assert.Single(cart.Items, i => i.SkuId == gone.Id);
        Assert.Equal(
            new CartLineBody(gone.Id, gone.SkuCode, product.Name, gone.VariantName, product.Slug, null, 2, null, false,
                null),
            line);
        Assert.Equal(1_000_000m, cart.Total);
        Assert.Equal(HttpStatusCode.NotFound, (await PutItemAsync(customer, gone.Id, 1)).StatusCode);
        Assert.Equal([kept.Id], (await RemoveItemAsync(customer, gone.Id)).Items.Select(i => i.SkuId));
    }

    [Fact]
    public async Task CartEndpoints_ProductDeactivatedAfterAdding_LineCanOnlyBeRemoved()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var (product, sku) = await NewSkuAsync(admin, 1_000_000m);
        await SetItemAsync(customer, sku.Id, 1);

        var deactivated = await admin.PutAsJsonAsync($"/api/admin/products/{product.Id}", new
        {
            categoryId = product.CategoryId,
            name = product.Name,
            brand = product.Brand,
            description = product.Description,
            specs = new { cpu = "N1" },
            isActive = false,
        }, Token);
        Assert.Equal(HttpStatusCode.OK, deactivated.StatusCode);
        var cart = await GetCartAsync(customer);
        var changeQuantity = await PutItemAsync(customer, sku.Id, 2);
        var afterRemove = await RemoveItemAsync(customer, sku.Id);

        var line = Assert.Single(cart.Items);
        Assert.Equal((false, 1, 0m), (line.IsAvailable, line.Quantity, cart.Total));
        Assert.Equal(HttpStatusCode.NotFound, changeQuantity.StatusCode);
        Assert.Empty(afterRemove.Items);
    }

    [Fact]
    public async Task PutItem_NewSkuIntoCartWith20Lines_Returns409CartFull()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var skus = await NewSkusAsync(admin, 21);
        foreach (var sku in skus.Take(20))
        {
            await SetItemAsync(customer, sku, 1);
        }

        var problem = await ProblemResponse.ReadAsync(await PutItemAsync(customer, skus[20], 1));
        var changeExisting = await SetItemAsync(customer, skus[0], 5);

        Assert.Equal((HttpStatusCode.Conflict, "cart_full"), (problem.Status, problem.Code));
        Assert.Equal(20, changeExisting.Items.Count);
        Assert.Equal(5, Assert.Single(changeExisting.Items, i => i.SkuId == skus[0]).Quantity);
    }

    [Theory]
    [InlineData("WarehouseStaff")]
    [InlineData("Admin")]
    public async Task CartEndpoints_StaffRoles_Return403(string role)
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var staff = factory.CreateApiClientAs(Guid.CreateVersion7(), role);

        var responses = new[]
        {
            await staff.GetAsync(CartUrl, Token),
            await PutItemAsync(staff, Guid.CreateVersion7(), 1),
            await staff.DeleteAsync(ItemUrl(Guid.CreateVersion7()), Token),
        };

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode));
    }

    /// <summary>A visible product with one active SKU at the given price, and no stock.</summary>
    private static async Task<(ProductBody Product, SkuBody Sku)> NewSkuAsync(HttpClient admin, decimal price)
    {
        var product = await CreateProductAsync(admin, (await CreateCategoryAsync(admin)).Id);
        return (product, await CreateSkuAsync(admin, product.Id, price));
    }
}

using System.Net;

using Gearnix.Api.IntegrationTests.Infrastructure;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;
using static Gearnix.Api.IntegrationTests.Ordering.CartApi;

namespace Gearnix.Api.IntegrationTests.Ordering;

/// <summary>Cart writes of one Customer at the same moment (Rule.md §9; issue #58, "Concurrency").</summary>
public sealed class CartConcurrencyTests(PostgresFixture postgres)
{
    private const int Parallel = 10;

    [Fact]
    public async Task PutItem_ParallelFirstWritesOfOneCustomer_CreateExactlyOneCartHoldingEveryLine()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var customerId = Guid.CreateVersion7();
        using var customer = factory.CreateApiClientAs(customerId, "Customer");
        var skus = await NewSkusAsync(admin, Parallel);

        // No cart exists yet: every request races to create it.
        var responses = await Task.WhenAll(skus.Select(sku => PutItemAsync(customer, sku, 1)));

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        Assert.Equal(skus.Order(), (await GetCartAsync(customer)).Items.Select(i => i.SkuId).Order());
        // The API cannot show two carts of one Customer, so only the database can prove there is exactly one.
        Assert.Equal(1, await CountCartsAsync(postgres.ConnectionString, customerId));
    }

    [Fact]
    public async Task PutItem_ParallelNewLinesIntoCartWith19Lines_ExactlyOneSucceedsAndTheCartStopsAt20()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var skus = await NewSkusAsync(admin, 19 + Parallel);
        foreach (var sku in skus.Take(19))
        {
            await SetItemAsync(customer, sku, 1);
        }

        // Each request sees 19 lines if it counts before the others insert; only one may add the 20th.
        var responses = await Task.WhenAll(skus.Skip(19).Select(sku => PutItemAsync(customer, sku, 1)));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(Parallel - 1, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(20, (await GetCartAsync(customer)).Items.Count);
    }

    [Fact]
    public async Task PutAndRemoveItem_ParallelOnTheSameCart_AllSucceedWithoutDeadlock()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var skus = await NewSkusAsync(admin, Parallel);
        foreach (var sku in skus)
        {
            await SetItemAsync(customer, sku, 1);
        }

        // Half the requests change a line, the other half remove another one. If PUT locked the line before the cart
        // while DELETE locked the cart before the line, two of them could each hold a lock the other needs (40P01).
        var responses = await Task.WhenAll(skus.Select((sku, i) => i % 2 == 0
            ? PutItemAsync(customer, sku, 3)
            : customer.DeleteAsync(ItemUrl(sku), Token)));

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        Assert.Equal(
            skus.Where((_, i) => i % 2 == 0).Select(sku => (sku, 3)).Order(),
            (await GetCartAsync(customer)).Items.Select(item => (item.SkuId, item.Quantity)).Order());
    }
}

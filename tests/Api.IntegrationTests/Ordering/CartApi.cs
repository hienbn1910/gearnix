using System.Net;
using System.Net.Http.Json;

using Gearnix.Api.IntegrationTests.Infrastructure;

using Npgsql;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;

namespace Gearnix.Api.IntegrationTests.Ordering;

/// <summary>Shortcuts for the cart endpoints, used the way the storefront uses them.</summary>
internal static class CartApi
{
    public const string CartUrl = "/api/cart";

    /// <summary>A client signed in as a new Customer of its own, so no test ever sees another test's cart.</summary>
    public static HttpClient NewCustomer(GearnixApiFactory factory) =>
        factory.CreateApiClientAs(Guid.CreateVersion7(), "Customer");

    public static string ItemUrl(Guid skuId) => $"{CartUrl}/items/{skuId}";

    public static Task<HttpResponseMessage> PutItemAsync(HttpClient client, Guid skuId, int quantity) =>
        client.PutAsJsonAsync(ItemUrl(skuId), new { quantity }, Token);

    public static async Task<CartBody> GetCartAsync(HttpClient client) =>
        await ReadCartAsync(await client.GetAsync(CartUrl, Token));

    public static async Task<CartBody> SetItemAsync(HttpClient client, Guid skuId, int quantity) =>
        await ReadCartAsync(await PutItemAsync(client, skuId, quantity));

    public static async Task<CartBody> RemoveItemAsync(HttpClient client, Guid skuId) =>
        await ReadCartAsync(await client.DeleteAsync(ItemUrl(skuId), Token));

    /// <summary>One visible product with <paramref name="count"/> active SKUs at 100,000 each; returns the SKU ids.</summary>
    public static async Task<List<Guid>> NewSkusAsync(HttpClient admin, int count)
    {
        var product = await CreateProductAsync(admin, (await CreateCategoryAsync(admin)).Id);
        var skus = new List<Guid>(count);
        for (var i = 0; i < count; i++)
        {
            skus.Add((await CreateSkuAsync(admin, product.Id, 100_000m)).Id);
        }

        return skus;
    }

    /// <summary>
    /// How many carts the Customer has. The API cannot show a second cart, or a cart with no lines, so only the database
    /// can prove these (Rule.md §9).
    /// </summary>
    public static async Task<long> CountCartsAsync(string connectionString, Guid customerId)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Token);
        await using var command = new NpgsqlCommand("SELECT count(*) FROM carts WHERE customer_id = @id", connection);
        command.Parameters.AddWithValue("id", customerId);
        return (long)(await command.ExecuteScalarAsync(Token))!; // count(*) is never null
    }

    public static async Task<CartBody> ReadCartAsync(HttpResponseMessage response)
    {
        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new InvalidOperationException(
                $"Expected 200, got {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(Token)}");
        }

        return await response.Content.ReadFromJsonAsync<CartBody>(Token)
            ?? throw new InvalidOperationException("Empty cart body.");
    }
}

internal sealed record CartBody(List<CartLineBody> Items, decimal Total);

internal sealed record CartLineBody(
    Guid SkuId,
    string SkuCode,
    string ProductName,
    string VariantName,
    string ProductSlug,
    decimal? UnitPrice,
    int Quantity,
    decimal? LineTotal,
    bool IsAvailable,
    string? StockStatus);

/// <summary>Compares carts by value: records holding a list compare the list by reference.</summary>
internal sealed class CartComparer : IEqualityComparer<CartBody>
{
    public static CartComparer Instance { get; } = new();

    public bool Equals(CartBody? x, CartBody? y) =>
        x is not null && y is not null && x.Total == y.Total && x.Items.SequenceEqual(y.Items);

    public int GetHashCode(CartBody obj) => obj.Total.GetHashCode();
}

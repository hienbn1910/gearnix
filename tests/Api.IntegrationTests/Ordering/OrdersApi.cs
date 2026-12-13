using System.Net;
using System.Net.Http.Json;

using Gearnix.Api.IntegrationTests.Catalog;

using Npgsql;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;

namespace Gearnix.Api.IntegrationTests.Ordering;

/// <summary>Shortcuts for checkout, used the way the storefront uses it.</summary>
internal static class OrdersApi
{
    public const string OrdersUrl = "/api/orders";

    public const string IdempotencyKeyHeader = "Idempotency-Key";

    /// <summary>A checkout body with valid shipping details; <paramref name="city"/> decides the preferred warehouse.</summary>
    public static object CheckoutBody(string city, params (Guid SkuId, int Quantity)[] items) => new
    {
        items = items.Select(item => new { skuId = item.SkuId, quantity = item.Quantity }),
        shippingName = "Nguyễn Văn An",
        shippingPhone = "0901234567",
        shippingAddress = "12 Phố Huế, Hai Bà Trưng",
        shippingCity = city,
    };

    /// <summary>POST /api/orders with <paramref name="body"/> and the key (a new one when not given).</summary>
    public static Task<HttpResponseMessage> PostCheckoutAsync(HttpClient client, object body, string? key = null) =>
        PostWithKeyHeaderAsync(client, body, key ?? Guid.NewGuid().ToString());

    /// <summary>POST /api/orders with exactly this Idempotency-Key header value; none at all when it is null.</summary>
    public static Task<HttpResponseMessage> PostWithKeyHeaderAsync(HttpClient client, object body, string? keyHeader)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, OrdersUrl) { Content = JsonContent.Create(body) };
        if (keyHeader is not null)
        {
            request.Headers.TryAddWithoutValidation(IdempotencyKeyHeader, keyHeader);
        }

        return client.SendAsync(request, Token);
    }

    /// <summary>Checks out and expects a new order (201).</summary>
    public static async Task<OrderCreatedBody> CheckoutAsync(HttpClient client, object body, string? key = null) =>
        await ReadOrderAsync(await PostCheckoutAsync(client, body, key), HttpStatusCode.Created);

    public static async Task<OrderCreatedBody> ReadOrderAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        if (response.StatusCode != expected)
        {
            throw new InvalidOperationException(
                $"Expected {(int)expected}, got {(int)response.StatusCode}: " +
                await response.Content.ReadAsStringAsync(Token));
        }

        return await response.Content.ReadFromJsonAsync<OrderCreatedBody>(Token)
            ?? throw new InvalidOperationException("Empty order body.");
    }
    public static string OrderUrl(Guid orderId) => $"{OrdersUrl}/{orderId}";

    /// <summary>GET /api/orders/{id}, expecting the order (200).</summary>
    public static async Task<OrderDetailBody> GetOrderAsync(HttpClient client, Guid orderId)
    {
        var response = await client.GetAsync(OrderUrl(orderId), Token);
        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new InvalidOperationException(
                $"Expected 200, got {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(Token)}");
        }

        return await response.Content.ReadFromJsonAsync<OrderDetailBody>(Token)
            ?? throw new InvalidOperationException("Empty order body.");
    }

    /// <summary>GET /api/orders with an optional query string, expecting a page (200).</summary>
    public static async Task<PageBody<OrderSummaryBody>> ListOrdersAsync(HttpClient client, string query = "")
    {
        var response = await client.GetAsync(query.Length == 0 ? OrdersUrl : $"{OrdersUrl}?{query}", Token);
        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new InvalidOperationException(
                $"Expected 200, got {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(Token)}");
        }

        return await response.Content.ReadFromJsonAsync<PageBody<OrderSummaryBody>>(Token)
            ?? throw new InvalidOperationException("Empty page body.");
    }

    /// <summary>
    /// The stored lines of an order, by SKU code. No endpoint shows them before W3-04 (order detail), so the snapshot is
    /// read from the database until then.
    /// </summary>
    public static async Task<List<OrderLineRow>> ReadOrderLinesAsync(string connectionString, Guid orderId)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Token);
        await using var command = new NpgsqlCommand(
            """
            SELECT sku_id, product_name_snapshot, variant_name_snapshot, sku_code_snapshot, unit_price, quantity, line_total
            FROM order_lines WHERE order_id = @id ORDER BY sku_code_snapshot
            """, connection);
        command.Parameters.AddWithValue("id", orderId);
        await using var reader = await command.ExecuteReaderAsync(Token);
        var rows = new List<OrderLineRow>();
        while (await reader.ReadAsync(Token))
        {
            rows.Add(new OrderLineRow(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
                reader.GetDecimal(4), reader.GetInt32(5), reader.GetDecimal(6)));
        }

        return rows;
    }

    /// <summary>How many orders the customer has: only the database can show that nothing was stored.</summary>
    public static async Task<long> CountOrdersAsync(string connectionString, Guid customerId)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Token);
        await using var command = new NpgsqlCommand("SELECT count(*) FROM orders WHERE customer_id = @id", connection);
        command.Parameters.AddWithValue("id", customerId);
        return (long)(await command.ExecuteScalarAsync(Token))!; // count(*) is never null
    }
}

internal sealed record OrderLineRow(
    Guid SkuId,
    string ProductName,
    string VariantName,
    string SkuCode,
    decimal UnitPrice,
    int Quantity,
    decimal LineTotal);

internal sealed record OrderDetailBody(
    Guid Id,
    string OrderNumber,
    string Status,
    decimal Subtotal,
    decimal Total,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset ServerNow,
    string ShippingName,
    string ShippingPhone,
    string ShippingAddress,
    string ShippingCity,
    List<OrderDetailLineBody> Lines);

internal sealed record OrderDetailLineBody(
    Guid SkuId,
    string SkuCode,
    string ProductName,
    string VariantName,
    decimal UnitPrice,
    int Quantity,
    decimal LineTotal);

internal sealed record OrderSummaryBody(
    Guid Id,
    string OrderNumber,
    string Status,
    decimal Total,
    int ItemCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt);

internal sealed record OrderCreatedBody(
    Guid Id, string OrderNumber, string Status, decimal Total, DateTimeOffset ExpiresAt, DateTimeOffset ServerNow);

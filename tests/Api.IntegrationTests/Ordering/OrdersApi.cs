using System.Net;
using System.Net.Http.Json;

using Gearnix.Api.IntegrationTests.Catalog;
using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.Modules.Ordering;

using Microsoft.Extensions.DependencyInjection;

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

    public static Task<OrderCreatedBody> ReadOrderAsync(HttpResponseMessage response, HttpStatusCode expected) =>
        ReadAsync<OrderCreatedBody>(response, expected);

    /// <summary>The body of <paramref name="response"/>; fails with the response text when the status is not the expected one.</summary>
    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, HttpStatusCode expected)
    {
        if (response.StatusCode != expected)
        {
            throw new InvalidOperationException(
                $"Expected {(int)expected}, got {(int)response.StatusCode}: " +
                await response.Content.ReadAsStringAsync(Token));
        }

        return await response.Content.ReadFromJsonAsync<T>(Token)
            ?? throw new InvalidOperationException($"Empty {typeof(T).Name} body.");
    }

    public static string OrderUrl(Guid orderId) => $"{OrdersUrl}/{orderId}";

    /// <summary>GET /api/orders/{id}, expecting the order (200).</summary>
    public static async Task<OrderDetailBody> GetOrderAsync(HttpClient client, Guid orderId) =>
        await ReadAsync<OrderDetailBody>(await client.GetAsync(OrderUrl(orderId), Token), HttpStatusCode.OK);

    /// <summary>POST /api/orders/{id}/cancel.</summary>
    public static Task<HttpResponseMessage> PostCancelAsync(HttpClient client, Guid orderId) =>
        client.PostAsync($"{OrderUrl(orderId)}/cancel", content: null, Token);

    /// <summary>Cancels and expects the updated order (200).</summary>
    public static async Task<OrderDetailBody> CancelAsync(HttpClient client, Guid orderId) =>
        await ReadAsync<OrderDetailBody>(await PostCancelAsync(client, orderId), HttpStatusCode.OK);

    /// <summary>
    /// One run of the expiry job, without waiting for its schedule; returns how many orders expired. It acts on every
    /// order in the database, so only tests with a database of their own may call it.
    /// </summary>
    public static async Task<int> ExpireOverdueAsync(GearnixApiFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<OrderExpiryService>().ExpireOverdueAsync(Token);
    }

    /// <summary>GET /api/orders with an optional query string, expecting a page (200).</summary>
    public static async Task<PageBody<OrderSummaryBody>> ListOrdersAsync(HttpClient client, string query = "") =>
        await ReadAsync<PageBody<OrderSummaryBody>>(
            await client.GetAsync(query.Length == 0 ? OrdersUrl : $"{OrdersUrl}?{query}", Token), HttpStatusCode.OK);

    /// <summary>
    /// Sets the payment deadline before the order's creation, as if the customer waited too long. No endpoint can do
    /// that. The order stays PendingPayment, because the expiry job does not run in tests by itself.
    /// </summary>
    public static Task MoveDeadlineIntoThePastAsync(string connectionString, Guid orderId) =>
        UpdateOrderAsync(connectionString, orderId, "expires_at = created_at - interval '1 second'");

    /// <summary>
    /// Sets the status directly, for tests about a status and not about how an order got there.
    /// The order's reservations are not touched.
    /// </summary>
    public static Task SetStatusAsync(string connectionString, Guid orderId, string status) =>
        UpdateOrderAsync(connectionString, orderId, "status = @status", new NpgsqlParameter("status", status));

    /// <param name="assignment">SQL written by the tests themselves, never outside input.</param>
    private static async Task UpdateOrderAsync(
        string connectionString, Guid orderId, string assignment, params NpgsqlParameter[] parameters)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Token);
        await using var command = new NpgsqlCommand($"UPDATE orders SET {assignment} WHERE id = @id", connection);
        command.Parameters.AddWithValue("id", orderId);
        command.Parameters.AddRange(parameters);
        Assert.Equal(1, await command.ExecuteNonQueryAsync(Token));
    }

    /// <summary>When the order was cancelled: stored, but not part of any response.</summary>
    public static async Task<DateTimeOffset> ReadCancelledAtAsync(string connectionString, Guid orderId)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Token);
        await using var command = new NpgsqlCommand("SELECT cancelled_at FROM orders WHERE id = @id", connection);
        command.Parameters.AddWithValue("id", orderId);
        await using var reader = await command.ExecuteReaderAsync(Token);
        Assert.True(await reader.ReadAsync(Token));
        return await reader.GetFieldValueAsync<DateTimeOffset>(0, Token);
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

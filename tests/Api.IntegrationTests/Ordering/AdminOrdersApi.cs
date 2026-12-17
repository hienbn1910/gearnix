using System.Net;
using System.Net.Http.Json;

using Gearnix.Api.IntegrationTests.Catalog;
using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.IntegrationTests.Payment;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;
using static Gearnix.Api.IntegrationTests.Ordering.OrdersApi;
using static Gearnix.Api.IntegrationTests.Payment.PaymentApi;

namespace Gearnix.Api.IntegrationTests.Ordering;

/// <summary>Shortcuts for the staff's order endpoints, used the way the admin app uses them.</summary>
internal static class AdminOrdersApi
{
    public const string AdminOrdersUrl = "/api/admin/orders";

    public static HttpClient NewStaff(GearnixApiFactory factory, Guid? staffId = null) =>
        factory.CreateApiClientAs(staffId ?? Guid.CreateVersion7(), "WarehouseStaff");

    /// <summary>GET /api/admin/orders with this query string, expecting a page (200).</summary>
    public static async Task<PageBody<StaffOrderItemBody>> ListStaffOrdersAsync(HttpClient client, string query)
    {
        var response = await client.GetAsync($"{AdminOrdersUrl}?{query}", Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<PageBody<StaffOrderItemBody>>(Token)
            ?? throw new InvalidOperationException("Empty order page body.");
    }

    /// <summary>GET /api/admin/orders/{id}, expecting the order (200).</summary>
    public static async Task<StaffOrderBody> GetStaffOrderAsync(HttpClient client, Guid orderId)
    {
        var response = await client.GetAsync($"{AdminOrdersUrl}/{orderId}", Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<StaffOrderBody>(Token)
            ?? throw new InvalidOperationException("Empty order body.");
    }

    /// <summary>POST /api/admin/orders/{id}/ship.</summary>
    public static Task<HttpResponseMessage> PostShipAsync(HttpClient client, Guid orderId) =>
        client.PostAsync($"{AdminOrdersUrl}/{orderId}/ship", content: null, Token);

    /// <summary>Ships and expects it to succeed (200).</summary>
    public static async Task<OrderStatusBody> ShipOrderAsync(HttpClient staff, Guid orderId) =>
        await ReadStatusAsync(await PostShipAsync(staff, orderId));

    /// <summary>POST /api/admin/orders/{id}/complete.</summary>
    public static Task<HttpResponseMessage> PostCompleteAsync(HttpClient client, Guid orderId) =>
        client.PostAsync($"{AdminOrdersUrl}/{orderId}/complete", content: null, Token);

    /// <summary>Completes and expects it to succeed (200).</summary>
    public static async Task<OrderStatusBody> CompleteOrderAsync(HttpClient staff, Guid orderId) =>
        await ReadStatusAsync(await PostCompleteAsync(staff, orderId));

    /// <summary>
    /// An order paid the real way: checkout, a started payment and the gateway's webhook. Needs a factory with the mock
    /// gateway (<see cref="NewDemoFactory(PostgresFixture, Action{Microsoft.Extensions.DependencyInjection.IServiceCollection}?)"/>).
    /// </summary>
    public static async Task<OrderCreatedBody> PlacePaidOrderAsync(
        GearnixApiFactory factory, HttpClient customer, params (Guid SkuId, int Quantity)[] items)
    {
        var order = await CheckoutAsync(customer, CheckoutBody("Hà Nội", items));
        var paymentId = (await StartPaymentAsync(customer, order.Id)).PaymentId;
        var response = await WebhookApi.PostSignedAsync(factory, WebhookApi.Body(paymentId, order.Id, order.Total));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return order;
    }

    private static async Task<OrderStatusBody> ReadStatusAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<OrderStatusBody>(Token)
            ?? throw new InvalidOperationException("Empty order status body.");
    }
}

internal sealed record OrderStatusBody(Guid Id, string Status, DateTimeOffset UpdatedAt);

internal sealed record StaffOrderItemBody(
    Guid Id,
    string OrderNumber,
    string Status,
    string? CustomerName,
    string WarehouseCode,
    int ItemCount,
    decimal Total,
    DateTimeOffset CreatedAt);

internal sealed record StaffOrderBody(
    Guid Id,
    string OrderNumber,
    string Status,
    string? CustomerName,
    Guid WarehouseId,
    string WarehouseCode,
    decimal Subtotal,
    decimal Total,
    string ShippingName,
    string ShippingPhone,
    string ShippingAddress,
    string ShippingCity,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? PaidAt,
    DateTimeOffset? ShippedAt,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? CancelledAt,
    DateTimeOffset? ExpiredAt,
    List<OrderDetailLineBody> Lines);

using System.Net;
using System.Net.Http.Json;

using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.IntegrationTests.Inventory;
using Gearnix.Api.IntegrationTests.Ordering;

using Microsoft.Extensions.DependencyInjection;

using Npgsql;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;
using static Gearnix.Api.IntegrationTests.Ordering.OrdersApi;

namespace Gearnix.Api.IntegrationTests.Payment;

/// <summary>Shortcuts for starting payments, used the way the storefront uses them.</summary>
internal static class PaymentApi
{
    /// <summary>The API as deployed for the demo: the mock gateway exists only in Development and Demo.</summary>
    public static GearnixApiFactory NewDemoFactory(
        PostgresFixture postgres, Action<IServiceCollection>? configureServices = null) =>
        new(postgres.ConnectionString, "Demo", configureServices: configureServices);

    /// <summary>An unpaid order of <paramref name="customer"/> for 2 units of a new SKU.</summary>
    public static async Task<OrderCreatedBody> PlaceOrderAsync(GearnixApiFactory factory, HttpClient customer)
    {
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (_, sku) = await InventoryApi.NewStockedSkuAsync(admin, units: 5);
        return await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 2)));
    }

    /// <summary>POST /api/orders/{id}/payments.</summary>
    public static Task<HttpResponseMessage> PostPaymentAsync(HttpClient client, Guid orderId) =>
        client.PostAsync($"{OrderUrl(orderId)}/payments", content: null, Token);

    /// <summary>Starts a payment and expects it to be created (201).</summary>
    public static async Task<StartedPaymentBody> StartPaymentAsync(HttpClient customer, Guid orderId)
    {
        var response = await PostPaymentAsync(customer, orderId);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<StartedPaymentBody>(Token))!; // a 201 always has a body
    }

    /// <summary>The stored payments of an order, oldest first: no endpoint shows them.</summary>
    public static async Task<List<StoredPayment>> ReadPaymentsAsync(string connectionString, Guid orderId)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Token);
        await using var command = new NpgsqlCommand(
            "SELECT id, amount, status, provider_transaction_id IS NULL FROM payments WHERE order_id = @id ORDER BY created_at, id",
            connection);
        command.Parameters.AddWithValue("id", orderId);
        await using var reader = await command.ExecuteReaderAsync(Token);
        var payments = new List<StoredPayment>();
        while (await reader.ReadAsync(Token))
        {
            payments.Add(new StoredPayment(
                reader.GetGuid(0), reader.GetDecimal(1), reader.GetString(2), reader.GetBoolean(3)));
        }

        return payments;
    }
}

internal sealed record StartedPaymentBody(Guid PaymentId, string PaymentUrl);

internal sealed record StoredPayment(Guid Id, decimal Amount, string Status, bool WaitsForProvider);

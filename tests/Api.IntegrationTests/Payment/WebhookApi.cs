using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Gearnix.Api.IntegrationTests.Infrastructure;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;

namespace Gearnix.Api.IntegrationTests.Payment;

/// <summary>Calls the webhook endpoint the way a payment gateway does (Workflow.md §7.9).</summary>
internal static class WebhookApi
{
    public const string WebhookUrl = "/api/payments/webhook";

    public static string Body(
        Guid paymentId, Guid orderId, decimal amount, string status = "Succeeded", string? transactionId = null) =>
        JsonSerializer.Serialize(new
        {
            paymentId,
            providerTransactionId = transactionId ?? $"TEST-{Guid.NewGuid():N}",
            orderId,
            amount,
            status,
        });

    /// <summary>Sends the body correctly signed, now or at <paramref name="sentAt"/>.</summary>
    public static Task<HttpResponseMessage> PostSignedAsync(
        GearnixApiFactory factory, string body, DateTimeOffset? sentAt = null)
    {
        var timestamp = (sentAt ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        return PostAsync(factory, body, timestamp, Sign(timestamp, body));
    }

    /// <summary>Sends exactly these headers; one that is null is left out.</summary>
    public static async Task<HttpResponseMessage> PostAsync(
        GearnixApiFactory factory, string body, string? timestamp, string? signature)
    {
        using var gateway = factory.CreateClient(); // no cookie and no CSRF header: not a browser
        using var request = new HttpRequestMessage(HttpMethod.Post, WebhookUrl)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        if (timestamp is not null)
        {
            request.Headers.TryAddWithoutValidation("X-Timestamp", timestamp);
        }

        if (signature is not null)
        {
            request.Headers.TryAddWithoutValidation("X-Signature", signature);
        }

        return await gateway.SendAsync(request, Token);
    }

    /// <summary>The signature as Workflow.md §7.9 defines it: HMAC-SHA256 of "{timestamp}.{rawBody}", lower-case hex.</summary>
    public static string Sign(string timestamp, string body, string secret = GearnixApiFactory.WebhookSecret) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{body}")));
}

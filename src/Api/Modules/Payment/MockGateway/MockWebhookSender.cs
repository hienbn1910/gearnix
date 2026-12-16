using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Mime;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;

using Gearnix.Api.Modules.Payment.Dtos;

using Microsoft.Extensions.Options;

namespace Gearnix.Api.Modules.Payment.MockGateway;

/// <summary>Sends the gateway's queued webhooks to the shop over HTTP, in the background (Workflow.md §7.9).</summary>
public sealed class MockWebhookSender(
    Channel<PaymentWebhook> queue,
    IHttpClientFactory httpClients,
    IOptions<MockGatewayOptions> gatewayOptions,
    IOptions<PaymentOptions> paymentOptions,
    TimeProvider timeProvider) : BackgroundService
{
    public const string HttpClientName = "MockGatewayWebhooks";
    public const string TimestampHeader = "X-Timestamp";
    public const string SignatureHeader = "X-Signature";

    private static readonly JsonSerializerOptions Json =
        new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var webhook in queue.Reader.ReadAllAsync(stoppingToken))
        {
            await SendAsync(webhook, stoppingToken);
        }
    }

    private async Task SendAsync(PaymentWebhook webhook, CancellationToken cancellationToken)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(webhook, Json);
        var timestamp = timeProvider.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        using var request = new HttpRequestMessage(HttpMethod.Post, gatewayOptions.Value.WebhookUrl)
        {
            // Exactly the signed bytes are sent.
            Content = new ByteArrayContent(body)
            {
                Headers = { ContentType = new MediaTypeHeaderValue(MediaTypeNames.Application.Json) },
            },
        };
        request.Headers.Add(TimestampHeader, timestamp);
        request.Headers.Add(SignatureHeader, WebhookSignature.Compute(paymentOptions.Value.WebhookSecret, timestamp, body));
        using var client = httpClients.CreateClient(HttpClientName);
        using var response = await client.SendAsync(request, cancellationToken);
    }
}

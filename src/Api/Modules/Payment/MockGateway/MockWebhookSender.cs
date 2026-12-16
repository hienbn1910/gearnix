using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Mime;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;

using Gearnix.Api.Modules.Payment.Dtos;

using Microsoft.Extensions.Options;

namespace Gearnix.Api.Modules.Payment.MockGateway;

/// <summary>
/// Sends the gateway's queued webhooks to the shop over HTTP, in the background (Workflow.md §7.9). A webhook that is not
/// accepted (any answer but 2xx, no answer, no connection) is retried after 1, 5 and 25 seconds and then given up, as
/// real gateways do. What is still waiting when the application stops is lost (accepted, Workflow.md §11.7).
/// </summary>
public sealed class MockWebhookSender(
    Channel<QueuedWebhook> queue,
    IHttpClientFactory httpClients,
    IOptions<MockGatewayOptions> gatewayOptions,
    IOptions<PaymentOptions> paymentOptions,
    TimeProvider timeProvider,
    ILogger<MockWebhookSender> logger) : BackgroundService
{
    public const string HttpClientName = "MockGatewayWebhooks";
    public const string TimestampHeader = "X-Timestamp";
    public const string SignatureHeader = "X-Signature";

    private static readonly TimeSpan AttemptTimeout = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan[] RetryDelays =
        [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(25)];

    private static readonly JsonSerializerOptions Json =
        new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    /// <summary>
    /// Takes webhooks as they arrive, until the application stops. Each one is delivered by a task of its own that is not
    /// awaited here, so one waiting for its delay or a retry never holds up the others. There is no limit on purpose: any
    /// limit could be filled with waiting webhooks.
    /// </summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var inProgress = new List<Task>();
        try
        {
            await foreach (var queued in queue.Reader.ReadAllAsync(stoppingToken))
            {
                inProgress.RemoveAll(delivery => delivery.IsCompleted);
                inProgress.Add(DeliverAsync(queued, stoppingToken));
            }
        }
        finally
        {
            await Task.WhenAll(inProgress); // stopping cancels them; wait until they have really ended
        }
    }

    private async Task DeliverAsync(QueuedWebhook queued, CancellationToken stoppingToken)
    {
        var webhook = queued.Webhook;
        if (queued.Delay > TimeSpan.Zero)
        {
            await Task.Delay(queued.Delay, timeProvider, stoppingToken);
        }

        // Serialized once: every attempt sends the same bytes.
        var body = JsonSerializer.SerializeToUtf8Bytes(webhook, Json);
        for (var attempt = 0; ; attempt++)
        {
            if (await TrySendAsync(webhook.PaymentId, body, stoppingToken))
            {
                logger.LogInformation("Mock gateway: webhook for payment {PaymentId} was accepted", webhook.PaymentId);
                return;
            }

            if (attempt == RetryDelays.Length)
            {
                logger.LogWarning("Mock gateway: gave up on the webhook for payment {PaymentId} after {Attempts} attempts",
                    webhook.PaymentId, attempt + 1);
                return;
            }

            await Task.Delay(RetryDelays[attempt], timeProvider, stoppingToken);
        }
    }

    /// <summary>One attempt, signed with the current time: a late retry must not look like an old webhook.</summary>
    private async Task<bool> TrySendAsync(Guid paymentId, byte[] body, CancellationToken stoppingToken)
    {
        using var timeout = new CancellationTokenSource(AttemptTimeout, timeProvider);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, stoppingToken);
        try
        {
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
            request.Headers.Add(
                SignatureHeader, WebhookSignature.Compute(paymentOptions.Value.WebhookSecret, timestamp, body));

            using var client = httpClients.CreateClient(HttpClientName);
            // Only the status matters, so the answer's body is not read.
            using var response = await client.SendAsync(
                request, HttpCompletionOption.ResponseHeadersRead, cancellation.Token);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogInformation("Mock gateway: webhook for payment {PaymentId} was answered with {StatusCode}",
                    paymentId, (int)response.StatusCode);
            }

            return response.IsSuccessStatusCode;
        }
        // Anything that goes wrong is a failed attempt: an exception leaving a background service would stop the whole
        // API. Only the application stopping ends the delivery.
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogInformation(exception, "Mock gateway: webhook for payment {PaymentId} could not be sent", paymentId);
            return false;
        }
    }
}

using System.Net;
using System.Threading.Channels;

namespace Gearnix.Api.IntegrationTests.Payment;

/// <summary>
/// Stands in for the shop's webhook endpoint (W4-02) at the system boundary: it answers the gateway's outgoing HTTP
/// requests and keeps what they contained.
/// </summary>
internal sealed class FakeWebhookReceiver : HttpMessageHandler
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private readonly Channel<ReceivedWebhook> _received = Channel.CreateUnbounded<ReceivedWebhook>();

    /// <summary>The answer to each request; 200 unless a test changes it.</summary>
    public Func<ReceivedWebhook, CancellationToken, Task<HttpStatusCode>> Answer { get; set; } =
        (_, _) => Task.FromResult(HttpStatusCode.OK);

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var webhook = new ReceivedWebhook(
            request.Method,
            request.RequestUri!, // always set by HttpClient
            request.Content!.Headers.ContentType?.MediaType,
            request.Headers.GetValues("X-Timestamp").Single(),
            request.Headers.GetValues("X-Signature").Single(),
            await request.Content.ReadAsStringAsync(cancellationToken));
        _received.Writer.TryWrite(webhook);
        return new HttpResponseMessage(await Answer(webhook, cancellationToken));
    }

    /// <summary>The next webhook, waiting for it if needed.</summary>
    public async Task<ReceivedWebhook> NextAsync()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(Patience);
        return await _received.Reader.ReadAsync(timeout.Token);
    }

    /// <summary>
    /// Expects that nothing more arrives. Absence cannot be awaited, so this gives the sender a moment of real time; it can
    /// miss a very late webhook but never fails without a reason.
    /// </summary>
    public async Task ExpectSilenceAsync()
    {
        await Task.Delay(TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken);
        Assert.False(_received.Reader.TryPeek(out var extra), $"Unexpected webhook: {extra?.Body}");
    }
}

internal sealed record ReceivedWebhook(
    HttpMethod Method, Uri Url, string? ContentType, string Timestamp, string Signature, string Body);

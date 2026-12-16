using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

using FluentValidation;

using Gearnix.Api.Common.Errors;
using Gearnix.Api.Common.Time;
using Gearnix.Api.Modules.Ordering;
using Gearnix.Api.Modules.Payment.Dtos;
using Gearnix.Api.Modules.Payment.Entities;

using Microsoft.Extensions.Options;

namespace Gearnix.Api.Modules.Payment;

/// <summary>Handles the payment gateway's webhooks (Workflow.md §7.9): first whether to believe it, then what it changes.</summary>
public sealed class PaymentWebhookService(
    PaymentRepository payments,
    IOrderingService ordering,
    IValidator<PaymentWebhook> validator,
    IOptions<PaymentOptions> options,
    TimeProvider timeProvider,
    ILogger<PaymentWebhookService> logger)
{
    /// <summary>How far a webhook's timestamp may be from now; an older one could be a recorded webhook sent again.</summary>
    private const int MaxClockDifferenceSeconds = 5 * 60;

    // Strict on purpose: a missing "status" must not silently become the first enum value, Succeeded.
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
    };

    /// <param name="rawBody">The bytes as received: the signature covers them, not their meaning.</param>
    public async Task<Result> HandleAsync(
        string timestamp, string signature, ReadOnlyMemory<byte> rawBody, CancellationToken cancellationToken)
    {
        if (FindReasonForDistrust(timestamp, signature, rawBody.Span) is { } reason)
        {
            logger.LogWarning("Payment webhook rejected: {Reason}", reason);
            return PaymentErrors.WebhookNotTrusted;
        }

        if (Parse(rawBody.Span) is not { } webhook)
        {
            logger.LogWarning("Payment webhook rejected: signed, but not a valid webhook");
            return PaymentErrors.InvalidWebhook;
        }

        await using var transaction = await payments.BeginTransactionAsync(cancellationToken);
        await payments.TrySettleAsync(webhook.PaymentId, PaymentStatus.Succeeded, webhook.ProviderTransactionId,
            UtcClock.UtcNow(timeProvider), cancellationToken);
        await ordering.MarkPaidAsync(webhook.OrderId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result.Success;
    }

    private string? FindReasonForDistrust(string timestamp, string signature, ReadOnlySpan<byte> rawBody)
    {
        if (!WebhookSignature.IsValid(options.Value.WebhookSecret, timestamp, rawBody, signature))
        {
            return "wrong signature";
        }

        var now = timeProvider.GetUtcNow().ToUnixTimeSeconds();
        return long.TryParse(timestamp, NumberStyles.None, CultureInfo.InvariantCulture, out var sentAt)
            && Math.Abs(now - sentAt) <= MaxClockDifferenceSeconds
                ? null
                : "timestamp too far from now";
    }

    private PaymentWebhook? Parse(ReadOnlySpan<byte> rawBody)
    {
        try
        {
            var webhook = JsonSerializer.Deserialize<PaymentWebhook>(rawBody, Json);
            return webhook is not null && validator.Validate(webhook).IsValid ? webhook : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

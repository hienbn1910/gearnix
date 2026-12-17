using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

using FluentValidation;

using Gearnix.Api.Common.Errors;
using Gearnix.Api.Common.Time;
using Gearnix.Api.Data;
using Gearnix.Api.Data.Configurations;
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

        // The order and the amount were fixed when the payment started, so reading them before the transaction is safe.
        var started = await payments.FindStartedAsync(webhook.PaymentId, cancellationToken);
        if (started is null || started.OrderId != webhook.OrderId)
        {
            return Contradiction(webhook, "no such payment for this order");
        }

        var amountMatches = webhook.Amount == started.Amount;
        var succeeded = webhook.Status == PaymentOutcome.Succeeded && amountMatches;

        PaymentStatus? settledAs;
        try
        {
            settledAs = await TransactionRetry.RunAsync(
                ct => SettleInTransactionAsync(webhook, succeeded, ct), cancellationToken);
        }
        catch (Exception exception)
            when (DatabaseFailures.IsUniqueViolation(exception, PaymentConfiguration.ProviderTransactionIdUniqueIndex))
        {
            return Contradiction(webhook, "its transaction id belongs to another payment");
        }

        if (settledAs is null)
        {
            // Settled before. Gateways send a webhook again when they miss our answer, so a duplicate is a success.
            return await payments.WasSettledByAsync(webhook.PaymentId, webhook.ProviderTransactionId, cancellationToken)
                ? Result.Success
                : Contradiction(webhook, "the payment was settled by another transaction");
        }

        LogSettled(webhook, settledAs.Value, amountMatches);
        return Result.Success;
    }

    /// <summary>
    /// Settles the payment and, when the money arrived, marks its order paid or, if the order no longer waits for money,
    /// the payment for a refund; all in one transaction. Returns the payment's new status, or null when it was settled
    /// before. Rows are locked in the order payment, order, reservations.
    /// </summary>
    private async Task<PaymentStatus?> SettleInTransactionAsync(
        PaymentWebhook webhook, bool succeeded, CancellationToken cancellationToken)
    {
        var status = succeeded ? PaymentStatus.Succeeded : PaymentStatus.Failed;
        var now = UtcClock.UtcNow(timeProvider);

        await using var transaction = await payments.BeginTransactionAsync(cancellationToken);
        if (!await payments.TrySettleAsync(
            webhook.PaymentId, status, webhook.ProviderTransactionId, now, cancellationToken))
        {
            return null;
        }

        if (succeeded && !await ordering.MarkPaidAsync(webhook.OrderId, cancellationToken))
        {
            // The money arrived, but the order is cancelled, expired or already paid: it has to go back.
            status = PaymentStatus.RefundRequired;
            await payments.RequireRefundAsync(webhook.PaymentId, now, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return status;
    }

    private Error Contradiction(PaymentWebhook webhook, string reason)
    {
        logger.LogWarning("Payment webhook for payment {PaymentId} and order {OrderId} refused: {Reason}",
            webhook.PaymentId, webhook.OrderId, reason);
        return PaymentErrors.InvalidWebhook;
    }

    private void LogSettled(PaymentWebhook webhook, PaymentStatus status, bool amountMatches)
    {
        if (!amountMatches)
        {
            logger.LogWarning("Payment {PaymentId} for order {OrderId} failed: the gateway reported another amount",
                webhook.PaymentId, webhook.OrderId);
        }
        else if (status == PaymentStatus.RefundRequired)
        {
            logger.LogWarning("Payment {PaymentId} must be refunded: order {OrderId} was no longer waiting for payment",
                webhook.PaymentId, webhook.OrderId);
        }
        else
        {
            logger.LogInformation("Payment {PaymentId} for order {OrderId} settled as {PaymentStatus}",
                webhook.PaymentId, webhook.OrderId, status);
        }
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

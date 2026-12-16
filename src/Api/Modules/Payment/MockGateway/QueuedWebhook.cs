using Gearnix.Api.Modules.Payment.Dtos;

namespace Gearnix.Api.Modules.Payment.MockGateway;

/// <summary>A webhook waiting to be sent.</summary>
/// <param name="Delay">How long the sender waits before the first attempt.</param>
public sealed record QueuedWebhook(PaymentWebhook Webhook, TimeSpan Delay);

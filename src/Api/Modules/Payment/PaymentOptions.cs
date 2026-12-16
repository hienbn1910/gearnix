using System.ComponentModel.DataAnnotations;

namespace Gearnix.Api.Modules.Payment;

/// <summary>Payment settings, from the "Payment" configuration section.</summary>
public sealed class PaymentOptions
{
    public const string SectionName = "Payment";

    /// <summary>
    /// The secret shared by the shop and the gateway to sign webhooks: user-secrets locally, an environment variable on
    /// the server. Never committed, never logged.
    /// </summary>
    [Required]
    [MinLength(32)]
    public string WebhookSecret { get; set; } = "";
}

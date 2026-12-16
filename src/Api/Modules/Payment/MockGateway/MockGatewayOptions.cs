using System.ComponentModel.DataAnnotations;

namespace Gearnix.Api.Modules.Payment.MockGateway;

/// <summary>Mock gateway settings, from the "MockGateway" configuration section.</summary>
public sealed class MockGatewayOptions
{
    public const string SectionName = "MockGateway";

    /// <summary>The absolute URL of the shop's webhook endpoint, as the gateway reaches it.</summary>
    [Required]
    [Url]
    public string WebhookUrl { get; set; } = "";
}

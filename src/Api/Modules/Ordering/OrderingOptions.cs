using System.ComponentModel.DataAnnotations;

namespace Gearnix.Api.Modules.Ordering;

/// <summary>Ordering settings, from the "Ordering" configuration section.</summary>
public sealed class OrderingOptions
{
    public const string SectionName = "Ordering";

    /// <summary>The payment deadline: how long an unpaid order keeps its stock reserved (Workflow.md §7.8).</summary>
    [Range(1, 1440)]
    public int PaymentTimeoutMinutes { get; set; } = 15;
}

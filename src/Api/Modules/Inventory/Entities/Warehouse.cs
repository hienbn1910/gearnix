namespace Gearnix.Api.Modules.Inventory.Entities;

/// <summary>A physical location holding stock, in a city (Workflow.md §6.2). Deactivated, never deleted.</summary>
public sealed class Warehouse
{
    public Guid Id { get; init; }

    /// <summary>The warehouse code, e.g. HN01. Set when the warehouse is created and never changed.</summary>
    public required string Code { get; init; }

    public required string Name { get; set; }

    /// <summary>Used to try the warehouse in the shipping city first at checkout (Workflow.md §7.4).</summary>
    public required string City { get; set; }

    /// <summary>
    /// An inactive warehouse takes no new reservations and does not count toward stock status; receipts, adjustments
    /// and shipping of existing reservations are still allowed (GLOSSARY.md).
    /// </summary>
    public bool IsActive { get; set; }

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Codes are stored trimmed and upper case, so <c>hn01</c> and <c>HN01</c> are the same code.</summary>
    public static string NormalizeCode(string code) => code.Trim().ToUpperInvariant();
}

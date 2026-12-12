namespace Gearnix.Api.Modules.Inventory.Entities;

/// <summary>Where a reservation is in its life (Workflow.md §7.3); stored as text.</summary>
public enum ReservationStatus
{
    /// <summary>Units held for an unpaid order; released when it is cancelled or expires.</summary>
    Active,

    /// <summary>The order is paid: the units stay held and are no longer released by expiry.</summary>
    Committed,

    /// <summary>The units were given back (cancellation or expiry).</summary>
    Released,

    /// <summary>The units left the warehouse with the order.</summary>
    Shipped,
}

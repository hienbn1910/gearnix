namespace Gearnix.Api.Modules.Ordering.Entities;

/// <summary>Where an order is in its life (GLOSSARY.md: Order; Workflow.md §7.3). Stored as text.</summary>
public enum OrderStatus
{
    /// <summary>Created by checkout; its stock is reserved until it is paid, cancelled or past its payment deadline.</summary>
    PendingPayment,

    /// <summary>Paid; its reservations are committed and no longer expire.</summary>
    Paid,

    /// <summary>Its units left the warehouse.</summary>
    Shipped,

    /// <summary>Delivered (simulated by warehouse staff).</summary>
    Completed,

    /// <summary>Cancelled by the customer before payment; its stock was released.</summary>
    Cancelled,

    /// <summary>Not paid before its payment deadline; its stock was released.</summary>
    Expired,
}

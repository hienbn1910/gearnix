namespace Gearnix.Api.Modules.Inventory.Entities;

/// <summary>What changed <c>OnHand</c> (Workflow.md §6.2); stored as text.</summary>
public enum StockMovementType
{
    Receipt,
    Shipment,
    Adjustment,
}

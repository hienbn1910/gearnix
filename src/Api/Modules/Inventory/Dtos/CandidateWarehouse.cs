namespace Gearnix.Api.Modules.Inventory.Dtos;

/// <summary>An active warehouse that holds a stock item for every SKU of an order (Workflow.md §7.4).</summary>
public sealed record CandidateWarehouse(Guid Id, string Code, string City);

namespace Gearnix.Api.Modules.Ordering.Dtos;

/// <summary>One order line as it was snapshotted at checkout.</summary>
public sealed record OrderLineResponse(
    Guid SkuId,
    string SkuCode,
    string ProductName,
    string VariantName,
    decimal UnitPrice,
    int Quantity,
    decimal LineTotal);

namespace Gearnix.Api.Modules.Catalog.Dtos;

/// <summary>What other screens need to name a SKU: its code and its product's name.</summary>
public sealed record SkuSummary(Guid SkuId, string SkuCode, string ProductName);

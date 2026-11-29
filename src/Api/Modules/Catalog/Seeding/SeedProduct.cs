using Gearnix.Api.Modules.Catalog.Dtos;

namespace Gearnix.Api.Modules.Catalog.Seeding;

/// <summary>
/// A seeded product: the request an Admin would send (its category id is filled in at seed time from
/// <paramref name="CategoryName"/>) and the requests for its SKUs.
/// </summary>
public sealed record SeedProduct(string CategoryName, ProductRequest Request, IReadOnlyList<SkuRequest> Skus);

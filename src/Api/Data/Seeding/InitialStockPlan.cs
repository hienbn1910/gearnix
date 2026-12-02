using Bogus;

using Gearnix.Api.Modules.Catalog.Seeding;

namespace Gearnix.Api.Data.Seeding;

/// <summary>
/// The demo's initial stock (Workflow.md §13.4). It lives outside the modules because it names SKUs by their Catalog
/// codes and warehouses by their Inventory codes; Inventory itself never knows Catalog data (ADR 0010).
/// The flash-buy SKU gets exactly 1 unit in HN01. Every other SKU is, by a fixed random draw, either out of stock
/// (about 10%), low on stock (1–5 units in one warehouse, about 15%) or in stock (6–40 units in each of 1–3
/// warehouses), so the storefront shows every stock status. The same codes always give the same plan.
/// </summary>
public static class InitialStockPlan
{
    public const int RandomSeed = 1910;

    private static readonly string[] WarehouseCodes = ["HN01", "HCM01", "DN01"];

    /// <summary>The seeded SKU codes, in seed-data order: the order the plan's random draws follow.</summary>
    public static IReadOnlyList<string> SeededSkuCodes() =>
        CatalogSeedData.BuildProducts().SelectMany(product => product.Skus).Select(sku => sku.SkuCode).ToList();

    public static IReadOnlyList<PlannedStock> Build(IReadOnlyList<string> skuCodes)
    {
        var random = new Randomizer(RandomSeed);
        var plan = new List<PlannedStock>();
        foreach (var skuCode in skuCodes)
        {
            if (skuCode == CatalogSeedCodes.FlashBuySku)
            {
                plan.Add(new PlannedStock(skuCode, "HN01", 1));
                continue;
            }

            var draw = random.Double();
            if (draw < 0.10)
            {
                continue; // out of stock: no stock item anywhere
            }

            if (draw < 0.25)
            {
                plan.Add(new PlannedStock(skuCode, random.ArrayElement(WarehouseCodes), random.Int(1, 5)));
                continue;
            }

            // In stock: more than 5 units in total, since even a single warehouse gets at least 6.
            foreach (var warehouseCode in random.Shuffle(WarehouseCodes).Take(random.Int(1, 3)))
            {
                plan.Add(new PlannedStock(skuCode, warehouseCode, random.Int(6, 40)));
            }
        }

        return plan;
    }
}

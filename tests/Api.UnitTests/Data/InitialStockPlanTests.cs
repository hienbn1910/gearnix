using Gearnix.Api.Data.Seeding;
using Gearnix.Api.Modules.Catalog.Seeding;
using Gearnix.Api.Modules.Inventory.Seeding;
using Gearnix.Api.Modules.Inventory.Validators;

namespace Gearnix.Api.UnitTests.Data;

/// <summary>The demo's initial stock (Workflow.md §13.4; issue #42, "Seeding").</summary>
public sealed class InitialStockPlanTests
{
    private static readonly IReadOnlyList<string> SkuCodes = InitialStockPlan.SeededSkuCodes();

    private static readonly IReadOnlyList<PlannedStock> Plan = InitialStockPlan.Build(SkuCodes);

    [Fact]
    public void Build_FlashBuySku_HasExactlyOneUnitInHN01Only()
    {
        Assert.Equal(
            [new PlannedStock(CatalogSeedCodes.FlashBuySku, "HN01", 1)],
            Plan.Where(line => line.SkuCode == CatalogSeedCodes.FlashBuySku));
    }

    [Fact]
    public void Build_OtherSkus_ShowAllThreeStockStatuses()
    {
        // Stock status thresholds (Workflow.md §7.1): OutOfStock 0, LowStock 1–5, InStock > 5.
        var totals = SkuCodes.Where(code => code != CatalogSeedCodes.FlashBuySku)
            .Select(code => Plan.Where(line => line.SkuCode == code).Sum(line => line.Quantity))
            .ToList();

        Assert.InRange(totals.Count(total => total == 0), 5, totals.Count / 4);
        Assert.InRange(totals.Count(total => total is >= 1 and <= 5), 5, totals.Count / 3);
        Assert.True(totals.Count(total => total > 5) > totals.Count / 2);
    }

    [Fact]
    public void Build_EveryLine_IsASeededWarehouseWithAPositiveQuantityAndAtMostOneLinePerPair()
    {
        Assert.All(Plan, line =>
        {
            Assert.Contains(line.WarehouseCode, WarehouseSeeder.Warehouses.Select(w => w.Code));
            Assert.InRange(line.Quantity, 1, 40);
        });
        Assert.Equal(Plan.Count, Plan.Select(line => (line.SkuCode, line.WarehouseCode)).Distinct().Count());
    }

    [Fact]
    public void Build_TwoCalls_ReturnTheSamePlan()
    {
        Assert.Equal(Plan, InitialStockPlan.Build(SkuCodes));
    }

    [Fact]
    public void ToReceipts_SplitsPerWarehouseIntoValidReceiptsOfAtMost100Lines()
    {
        // 250 lines in one warehouse and 1 in another: 3 receipts for the first, 1 for the second.
        var hanoi = Guid.CreateVersion7();
        var danang = Guid.CreateVersion7();
        var lines = Enumerable.Range(0, 250).Select(_ => new StockSeedLine(Guid.CreateVersion7(), hanoi, 2))
            .Append(new StockSeedLine(Guid.CreateVersion7(), danang, 1))
            .ToList();
        var validator = new GoodsReceiptRequestValidator();

        var receipts = StockSeeder.ToReceipts(lines);

        Assert.Equal([100, 100, 50, 1], receipts.Select(receipt => receipt.Lines.Count));
        Assert.Equal([hanoi, hanoi, hanoi, danang], receipts.Select(receipt => receipt.WarehouseId));
        Assert.All(receipts, receipt => Assert.True(validator.Validate(receipt).IsValid));
        Assert.Equal(
            lines.Select(line => line.SkuId).Order(),
            receipts.SelectMany(receipt => receipt.Lines).Select(line => line.SkuId).Order());
    }

}

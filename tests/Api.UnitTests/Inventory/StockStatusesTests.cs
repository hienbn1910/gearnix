using Gearnix.Api.Modules.Inventory;
using Gearnix.Api.Modules.Inventory.Dtos;

namespace Gearnix.Api.UnitTests.Inventory;

/// <summary>The stock status rule of Workflow.md §7.1: more than 5 available, 1–5, or 0.</summary>
public sealed class StockStatusesTests
{
    [Theory]
    [InlineData(0, StockStatus.OutOfStock)]
    [InlineData(1, StockStatus.LowStock)]
    [InlineData(5, StockStatus.LowStock)]
    [InlineData(6, StockStatus.InStock)]
    [InlineData(1_000_000, StockStatus.InStock)]
    public void FromAvailable_MapsUnitsAvailableToAStatus(int available, StockStatus expected)
    {
        Assert.Equal(expected, StockStatuses.FromAvailable(available));
    }
}

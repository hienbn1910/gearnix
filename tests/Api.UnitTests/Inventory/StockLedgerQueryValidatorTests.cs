using Gearnix.Api.Modules.Inventory;
using Gearnix.Api.Modules.Inventory.Dtos;
using Gearnix.Api.Modules.Inventory.Validators;

namespace Gearnix.Api.UnitTests.Inventory;

public sealed class StockLedgerQueryValidatorTests
{
    private readonly StockLedgerQueryValidator _validator = new();

    private static StockLedgerQuery Query(
        Guid? skuId = null, Guid? warehouseId = null, string? cursor = null, int pageSize = 20, bool withIds = true) =>
        new()
        {
            SkuId = withIds ? skuId ?? Guid.CreateVersion7() : skuId,
            WarehouseId = withIds ? warehouseId ?? Guid.CreateVersion7() : warehouseId,
            Cursor = cursor,
            PageSize = pageSize,
        };

    [Fact]
    public void Validate_BothIdsAndNoCursor_IsValid()
    {
        Assert.True(_validator.Validate(Query()).IsValid);
    }

    [Fact]
    public void Validate_CursorFromAnEarlierPage_IsValid()
    {
        var cursor = new LedgerCursor(DateTimeOffset.UtcNow, Guid.CreateVersion7()).Encode();

        Assert.True(_validator.Validate(Query(cursor: cursor)).IsValid);
    }

    [Fact]
    public void Validate_MissingIds_FailsOnBoth()
    {
        var result = _validator.Validate(Query(withIds: false));

        Assert.Equal(["SkuId", "WarehouseId"], result.Errors.Select(e => e.PropertyName).Distinct().Order());
    }

    [Fact]
    public void Validate_EmptyGuid_IsRefused()
    {
        Assert.False(_validator.Validate(Query(skuId: Guid.Empty)).IsValid);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(100, true)]
    [InlineData(0, false)]
    [InlineData(101, false)]
    public void Validate_PageSize_From1To100(int pageSize, bool expectedValid)
    {
        Assert.Equal(expectedValid, _validator.Validate(Query(pageSize: pageSize)).IsValid);
    }

    [Fact]
    public void Validate_BrokenCursor_FailsOnCursor()
    {
        var error = Assert.Single(_validator.Validate(Query(cursor: "not-a-cursor")).Errors);

        Assert.Equal("Cursor", error.PropertyName);
    }
}

using Gearnix.Api.Modules.Inventory.Dtos;
using Gearnix.Api.Modules.Inventory.Validators;

namespace Gearnix.Api.UnitTests.Inventory;

public sealed class GoodsReceiptRequestValidatorTests
{
    private readonly GoodsReceiptRequestValidator _validator = new();

    [Fact]
    public void Validate_OneValidLine_IsValid()
    {
        Assert.True(_validator.Validate(Receipt(Line(5))).IsValid);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(10_000, true)]
    [InlineData(0, false)]
    [InlineData(-3, false)]
    [InlineData(10_001, false)]
    public void Validate_Quantity_ValidOnlyFrom1To10000(int quantity, bool expectedValid)
    {
        Assert.Equal(expectedValid, _validator.Validate(Receipt(Line(quantity))).IsValid);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(100, true)]
    [InlineData(0, false)]
    [InlineData(101, false)]
    public void Validate_LineCount_ValidOnlyFrom1To100(int lineCount, bool expectedValid)
    {
        var lines = Enumerable.Range(0, lineCount).Select(_ => Line(1)).ToArray();

        Assert.Equal(expectedValid, _validator.Validate(Receipt(lines)).IsValid);
    }

    [Fact]
    public void Validate_SameSkuTwice_IsInvalidOnLines()
    {
        var line = Line(1);

        var result = _validator.Validate(Receipt(line, Line(2), line with { Quantity = 3 }));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.PropertyName == "Lines");
    }

    [Fact]
    public void Validate_EmptyIds_AreInvalid()
    {
        var result = _validator.Validate(new GoodsReceiptRequest(Guid.Empty, [Line(1) with { SkuId = Guid.Empty }]));

        Assert.Contains(result.Errors, error => error.PropertyName == "WarehouseId");
        Assert.Contains(result.Errors, error => error.PropertyName == "Lines[0].SkuId");
    }

    [Fact]
    public void Validate_MissingLines_IsInvalidWithoutThrowing()
    {
        // A JSON body may omit "lines" even though the record declares it non-nullable.
        Assert.False(_validator.Validate(new GoodsReceiptRequest(Guid.CreateVersion7(), null!)).IsValid);
    }

    private static GoodsReceiptRequest Receipt(params GoodsReceiptLineRequest[] lines) =>
        new(Guid.CreateVersion7(), lines);

    private static GoodsReceiptLineRequest Line(int quantity) => new(Guid.CreateVersion7(), quantity);
}

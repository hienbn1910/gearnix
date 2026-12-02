using Gearnix.Api.Modules.Inventory.Dtos;
using Gearnix.Api.Modules.Inventory.Validators;

namespace Gearnix.Api.UnitTests.Inventory;

public sealed class StockAdjustmentRequestValidatorTests
{
    private static readonly StockAdjustmentRequest Valid =
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), -3, "Stock count");

    private readonly StockAdjustmentRequestValidator _validator = new();

    [Theory]
    [InlineData(1, true)]
    [InlineData(-1, true)]
    [InlineData(10_000, true)]
    [InlineData(-10_000, true)]
    [InlineData(0, false)]
    [InlineData(10_001, false)]
    [InlineData(-10_001, false)]
    public void Validate_QuantityDelta_ValidOnlyNonZeroWithin10000(int quantityDelta, bool expectedValid)
    {
        Assert.Equal(expectedValid, _validator.Validate(Valid with { QuantityDelta = quantityDelta }).IsValid);
    }

    [Theory]
    [InlineData("Damaged", true)]
    [InlineData("  Lost  ", true)] // trimmed before checking
    [InlineData("abc", true)]
    [InlineData("ab", false)]
    [InlineData("  ab  ", false)]
    [InlineData("     ", false)]
    [InlineData("", false)]
    public void Validate_Reason_Required3To500CharactersAfterTrim(string reason, bool expectedValid)
    {
        Assert.Equal(expectedValid, _validator.Validate(Valid with { Reason = reason }).IsValid);
    }

    [Theory]
    [InlineData(500, true)]
    [InlineData(501, false)]
    public void Validate_ReasonLength_AtMost500(int length, bool expectedValid)
    {
        Assert.Equal(expectedValid, _validator.Validate(Valid with { Reason = new string('x', length) }).IsValid);
    }

    [Fact]
    public void Validate_EmptyIds_AreInvalid()
    {
        var result = _validator.Validate(Valid with { SkuId = Guid.Empty, WarehouseId = Guid.Empty });

        Assert.Contains(result.Errors, error => error.PropertyName == "SkuId");
        Assert.Contains(result.Errors, error => error.PropertyName == "WarehouseId");
    }

    [Fact]
    public void Validate_MissingReason_IsInvalidWithoutThrowing()
    {
        // A JSON body may omit "reason" even though the record declares it non-nullable.
        Assert.False(_validator.Validate(Valid with { Reason = null! }).IsValid);
    }
}

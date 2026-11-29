using Gearnix.Api.Modules.Identity.Entities;
using Gearnix.Api.Modules.Inventory.Dtos;
using Gearnix.Api.Modules.Inventory.Seeding;
using Gearnix.Api.Modules.Inventory.Validators;

namespace Gearnix.Api.UnitTests.Inventory;

public sealed class WarehouseValidatorsTests
{
    private static readonly CreateWarehouseRequest ValidCreate = new("HN01", "Kho Hà Nội", "Hà Nội");

    private static readonly UpdateWarehouseRequest ValidUpdate = new("Kho Hà Nội", "Hà Nội", true);

    private readonly CreateWarehouseRequestValidator _create = new();

    private readonly UpdateWarehouseRequestValidator _update = new();

    [Theory]
    [InlineData("HN01", true)]
    [InlineData("  hn01  ", true)] // trimmed and upper-cased before checking
    [InlineData("HN", true)]
    [InlineData("ABCDE12345", true)]
    [InlineData("H", false)]
    [InlineData("ABCDE123456", false)]
    [InlineData("HN-01", false)]
    [InlineData("HN 01", false)]
    [InlineData("HÀ01", false)]
    [InlineData("hnı1", false)] // dotless i upper-cases to an ASCII "I" but is not A-Z
    [InlineData("", false)]
    public void Create_CodeFormat_ValidOnly2To10LettersOrDigits(string code, bool expectedValid)
    {
        Assert.Equal(expectedValid, _create.Validate(ValidCreate with { Code = code }).IsValid);
    }

    [Theory]
    [InlineData("Kho Hà Nội", true)]
    [InlineData("  ", false)]
    [InlineData("", false)]
    public void Create_Name_RequiredAfterTrim(string name, bool expectedValid)
    {
        Assert.Equal(expectedValid, _create.Validate(ValidCreate with { Name = name }).IsValid);
    }

    [Theory]
    [InlineData(100, true)]
    [InlineData(101, false)]
    public void Create_NameAndCityLength_AtMost100(int length, bool expectedValid)
    {
        var text = new string('x', length);

        Assert.Equal(expectedValid, _create.Validate(ValidCreate with { Name = text }).IsValid);
        Assert.Equal(expectedValid, _create.Validate(ValidCreate with { City = text }).IsValid);
    }

    [Theory]
    [InlineData("  ", false)]
    [InlineData("", false)]
    public void Create_City_RequiredAfterTrim(string city, bool expectedValid)
    {
        Assert.Equal(expectedValid, _create.Validate(ValidCreate with { City = city }).IsValid);
    }

    [Fact]
    public void Create_MissingFields_IsInvalidWithoutThrowing()
    {
        // A JSON body may omit fields even though the record declares them non-nullable.
        var request = new CreateWarehouseRequest(null!, null!, null!);

        Assert.False(_create.Validate(request).IsValid);
    }

    [Theory]
    [InlineData("Kho", "Huế", true)]
    [InlineData(" ", "Huế", false)]
    [InlineData("Kho", "", false)]
    public void Update_NameAndCity_RequiredAfterTrim(string name, string city, bool expectedValid)
    {
        Assert.Equal(expectedValid, _update.Validate(ValidUpdate with { Name = name, City = city }).IsValid);
    }

    [Theory]
    [InlineData(100, true)]
    [InlineData(101, false)]
    public void Update_NameAndCityLength_AtMost100(int length, bool expectedValid)
    {
        var text = new string('x', length);

        Assert.Equal(expectedValid, _update.Validate(ValidUpdate with { Name = text }).IsValid);
        Assert.Equal(expectedValid, _update.Validate(ValidUpdate with { City = text }).IsValid);
    }

    [Fact]
    public void SeededWarehouses_AllPassTheCreateValidator()
    {
        // The seeder calls the service directly, skipping the HTTP validation filter.
        Assert.All(WarehouseSeeder.Warehouses, warehouse => Assert.True(_create.Validate(warehouse).IsValid));
    }

    [Fact]
    public void CityMaxLength_EqualsTheLimitOnAUsersCity()
    {
        // Checkout compares a warehouse's city with the shipping city (Workflow.md §7.4); the limits must not drift.
        Assert.Equal(AppUser.CityMaxLength, WarehouseTextRules.CityMaxLength);
    }
}

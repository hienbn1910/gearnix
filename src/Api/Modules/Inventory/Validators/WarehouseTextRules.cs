namespace Gearnix.Api.Modules.Inventory.Validators;

/// <summary>Limits for a warehouse's name and city, shared by the create and update validators.</summary>
public static class WarehouseTextRules
{
    public const int NameMaxLength = 100;

    /// <summary>Kept equal to the limit on a user's city, which checkout compares with it (Workflow.md §7.4).</summary>
    public const int CityMaxLength = 100;

    /// <summary>The JSON body may omit a field even though the record declares it non-nullable.</summary>
    public static string? Trim(string? value) => value?.Trim();
}

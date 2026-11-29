namespace Gearnix.Api.Modules.Inventory;

public static class InventorySetup
{
    public static IServiceCollection AddInventoryModule(this IServiceCollection services)
    {
        services.AddScoped<WarehouseRepository>();
        services.AddScoped<WarehouseService>();
        return services;
    }
}

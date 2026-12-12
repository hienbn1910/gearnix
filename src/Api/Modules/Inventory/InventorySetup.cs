namespace Gearnix.Api.Modules.Inventory;

public static class InventorySetup
{
    public static IServiceCollection AddInventoryModule(this IServiceCollection services)
    {
        services.AddScoped<WarehouseRepository>();
        services.AddScoped<WarehouseService>();
        services.AddScoped<StockRepository>();
        services.AddScoped<GoodsReceiptService>();
        services.AddScoped<StockAdjustmentService>();
        services.AddScoped<ReservationRepository>();
        services.AddScoped<IInventoryService, InventoryService>();
        services.AddScoped<Seeding.StockSeeder>();
        services.AddScoped<Seeding.WarehouseSeeder>();
        return services;
    }
}

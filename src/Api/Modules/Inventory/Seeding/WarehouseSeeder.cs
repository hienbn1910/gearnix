using Gearnix.Api.Modules.Inventory.Dtos;

namespace Gearnix.Api.Modules.Inventory.Seeding;

/// <summary>
/// Seeds the three demo warehouses (Workflow.md §13.4) through the same service the Admin endpoint uses, so codes
/// are normalized the normal way. Idempotent by warehouse code: a missing warehouse is created; an existing one is
/// left exactly as it is, even if an Admin has renamed or deactivated it.
/// </summary>
public sealed class WarehouseSeeder(
    WarehouseRepository warehouseRepository,
    WarehouseService warehouseService,
    ILogger<WarehouseSeeder> logger)
{
    public static readonly IReadOnlyList<CreateWarehouseRequest> Warehouses =
    [
        new("HN01", "Kho Hà Nội", "Hà Nội"),
        new("HCM01", "Kho TP.HCM", "TP.HCM"),
        new("DN01", "Kho Đà Nẵng", "Đà Nẵng"),
    ];

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        // What already exists is read in one query instead of one query per warehouse.
        var existing = await warehouseRepository.GetExistingCodesAsync(
            Warehouses.Select(warehouse => warehouse.Code).ToList(), cancellationToken);

        var created = 0;
        foreach (var warehouse in Warehouses.Where(warehouse => !existing.Contains(warehouse.Code)))
        {
            var result = await warehouseService.CreateAsync(warehouse, cancellationToken);
            if (!result.IsSuccess)
            {
                // Seed data is fixed, so an error here is a bug or a broken database: stop loudly.
                throw new InvalidOperationException($"Seeding warehouse '{warehouse.Code}' failed: {result.Error.Code}.");
            }

            created++;
        }

        logger.LogInformation(
            "Warehouse seed: {WarehousesCreated} created, {WarehousesKept} kept", created, Warehouses.Count - created);
    }
}

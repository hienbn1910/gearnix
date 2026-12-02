using System.Net;
using System.Net.Http.Json;

using Gearnix.Api.IntegrationTests.Identity;
using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.Modules.Inventory.Seeding;

namespace Gearnix.Api.IntegrationTests.Inventory;

/// <summary>
/// GET /api/admin/stock/movements: the stock ledger of one stock item, newest first, with keyset pagination
/// (Workflow.md §9; issue #48). Stock is set up through goods receipts and adjustments (CLAUDE.md invariant 10).
/// </summary>
public sealed class AdminStockLedgerTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Ledger_ReturnsTheStockItemsMovementsNewestFirst()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        var adminId = Guid.CreateVersion7(); // not an account, so the ledger has no name for it
        using var admin = factory.CreateApiClientAs(adminId, "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 2);
        var receipt = await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 5), (skus[1], 9));
        await InventoryApi.ReadCreatedAdjustmentAsync(admin, skus[0], warehouseId, -2, "Damaged");

        var page = await InventoryApi.GetLedgerAsync(admin, skus[0], warehouseId);

        Assert.Null(page.NextCursor);
        Assert.Equal(
            [
                ("Adjustment", -2, 3, (string?)null, (Guid?)null, (string?)"Damaged", adminId, (string?)null),
                ("Receipt", 5, 5, "GoodsReceipt", receipt.ReceiptId, null, adminId, null),
            ],
            page.Items.Select(m => (m.Type, m.QuantityDelta, m.OnHandAfter, m.ReferenceType, m.ReferenceId, m.Reason,
                m.CreatedBy, m.CreatedByName)));
        Assert.True(page.Items[0].CreatedAt >= page.Items[1].CreatedAt);
        Assert.All(page.Items, m => Assert.NotEqual(Guid.Empty, m.Id));
    }

    [Fact]
    public async Task Ledger_ShowsTheFullNameOfTheAccountThatMadeEachMovement()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 1);
        var staffId = await RegisterAccountAsync(factory, "Trần Thị Kho");
        using var staff = factory.CreateApiClientAs(staffId, "WarehouseStaff");
        await InventoryApi.ReceiveAsync(staff, warehouseId, (skus[0], 4));

        var movement = Assert.Single((await InventoryApi.GetLedgerAsync(staff, skus[0], warehouseId)).Items);

        Assert.Equal((staffId, "Trần Thị Kho"), (movement.CreatedBy, movement.CreatedByName));
    }

    [Fact]
    public async Task Ledger_SeededMovement_HasTheSeedActorAndNoName()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        // The seed records its goods receipts under the seed actor, a fixed id that is not an account.
        using var seed = factory.CreateApiClientAs(SeedActor.Id, "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 1);
        await InventoryApi.ReceiveAsync(seed, warehouseId, (skus[0], 10));

        var movement = Assert.Single((await InventoryApi.GetLedgerAsync(admin, skus[0], warehouseId)).Items);

        Assert.Equal((SeedActor.Id, (string?)null), (movement.CreatedBy, movement.CreatedByName));
    }

    [Fact]
    public async Task Ledger_WalkingEveryPageWithNextCursor_ReturnsEachMovementOnceNewestFirst()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (skuId, warehouseId) = await StockItemWithMovementsAsync(admin, count: 7); // OnHandAfter 1, 2, …, 7

        var first = await InventoryApi.GetLedgerAsync(admin, skuId, warehouseId, pageSize: 3);
        var second = await InventoryApi.GetLedgerAsync(admin, skuId, warehouseId, first.NextCursor, pageSize: 3);
        var third = await InventoryApi.GetLedgerAsync(admin, skuId, warehouseId, second.NextCursor, pageSize: 3);

        Assert.Equal([7, 6, 5], first.Items.Select(m => m.OnHandAfter));
        Assert.Equal([4, 3, 2], second.Items.Select(m => m.OnHandAfter));
        Assert.Equal([1], third.Items.Select(m => m.OnHandAfter));
        Assert.NotNull(first.NextCursor);
        Assert.NotNull(second.NextCursor);
        Assert.Null(third.NextCursor);
        Assert.Equal(7, first.Items.Concat(second.Items).Concat(third.Items).Select(m => m.Id).Distinct().Count());
    }

    [Fact]
    public async Task Ledger_LastPageExactlyFull_HasNoNextCursor()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (skuId, warehouseId) = await StockItemWithMovementsAsync(admin, count: 6);

        var first = await InventoryApi.GetLedgerAsync(admin, skuId, warehouseId, pageSize: 3);
        var second = await InventoryApi.GetLedgerAsync(admin, skuId, warehouseId, first.NextCursor, pageSize: 3);

        Assert.Equal([3, 2, 1], second.Items.Select(m => m.OnHandAfter));
        Assert.Null(second.NextCursor);
    }

    [Fact]
    public async Task Ledger_MovementsWrittenBetweenPages_NeitherRepeatNorHideOlderMovements()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (skuId, warehouseId) = await StockItemWithMovementsAsync(admin, count: 5);

        var first = await InventoryApi.GetLedgerAsync(admin, skuId, warehouseId, pageSize: 2);
        await InventoryApi.ReadCreatedAdjustmentAsync(admin, skuId, warehouseId, 1); // OnHandAfter 6
        await InventoryApi.ReadCreatedAdjustmentAsync(admin, skuId, warehouseId, 1); // OnHandAfter 7
        var second = await InventoryApi.GetLedgerAsync(admin, skuId, warehouseId, first.NextCursor, pageSize: 2);
        var third = await InventoryApi.GetLedgerAsync(admin, skuId, warehouseId, second.NextCursor, pageSize: 2);

        // With OFFSET, the two new movements would push 5 and 4 onto the second page and show them twice.
        Assert.Equal([5, 4, 3, 2, 1],
            first.Items.Concat(second.Items).Concat(third.Items).Select(m => m.OnHandAfter));
        Assert.Null(third.NextCursor);
    }

    [Fact]
    public async Task Ledger_UnknownSkuOrWarehouse_Returns200WithAnEmptyList()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");

        var page = await InventoryApi.GetLedgerAsync(admin, Guid.CreateVersion7(), Guid.CreateVersion7());

        Assert.Empty(page.Items);
        Assert.Null(page.NextCursor);
    }

    public static TheoryData<string, string> InvalidQueries => new()
    {
        { "warehouseId=" + Guid.CreateVersion7(), "skuId" },
        { "skuId=" + Guid.CreateVersion7(), "warehouseId" },
        { $"skuId={Guid.Empty}&warehouseId={Guid.CreateVersion7()}", "skuId" },
        { $"skuId={Guid.CreateVersion7()}&warehouseId={Guid.CreateVersion7()}&cursor=not-a-cursor", "cursor" },
        { $"skuId={Guid.CreateVersion7()}&warehouseId={Guid.CreateVersion7()}&cursor=AAAA%2B%2F", "cursor" },
        { $"skuId={Guid.CreateVersion7()}&warehouseId={Guid.CreateVersion7()}&pageSize=0", "pageSize" },
        { $"skuId={Guid.CreateVersion7()}&warehouseId={Guid.CreateVersion7()}&pageSize=101", "pageSize" },
    };

    [Theory]
    [MemberData(nameof(InvalidQueries))]
    public async Task Ledger_InvalidQuery_Returns400ValidationFailedOnTheField(string query, string field)
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var staff = factory.CreateApiClientAs(Guid.CreateVersion7(), "WarehouseStaff");

        var problem = await ProblemResponse.ReadAsync(
            await staff.GetAsync("/api/admin/stock/movements?" + query, InventoryApi.Token));

        Assert.Equal((HttpStatusCode.BadRequest, "validation_failed"), (problem.Status, problem.Code));
        Assert.True(problem.Body.GetProperty("errors").TryGetProperty(field, out _), problem.RawBody);
    }

    /// <summary>
    /// A new stock item with <paramref name="count"/> movements: a receipt of 1, then adjustments of +1, so the
    /// movements' OnHandAfter values are 1, 2, …, count in the order they were written.
    /// </summary>
    private static async Task<(Guid SkuId, Guid WarehouseId)> StockItemWithMovementsAsync(HttpClient admin, int count)
    {
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 1);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 1));
        for (var i = 1; i < count; i++)
        {
            await InventoryApi.ReadCreatedAdjustmentAsync(admin, skus[0], warehouseId, 1);
        }

        return (skus[0], warehouseId);
    }

    /// <summary>A real account, registered through the API; returns its user id.</summary>
    private static async Task<Guid> RegisterAccountAsync(GearnixApiFactory factory, string fullName)
    {
        using var client = factory.CreateApiClient();
        var response = await client.PostAsJsonAsync("/api/auth/register",
            new { email = AuthEndpointsTests.UniqueEmail(), password = "correct horse battery", fullName },
            InventoryApi.Token);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var account = await response.Content.ReadFromJsonAsync<AccountBody>(InventoryApi.Token);
        return account?.Id ?? throw new InvalidOperationException("Empty account body.");
    }

    private sealed record AccountBody(Guid Id, string FullName);
}

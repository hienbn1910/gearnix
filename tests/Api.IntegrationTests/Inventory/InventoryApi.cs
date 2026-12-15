using System.Net;
using System.Net.Http.Json;

namespace Gearnix.Api.IntegrationTests.Inventory;

/// <summary>Shortcuts for building inventory data through the admin API, the way an Admin would.</summary>
internal static class InventoryApi
{
    private const string CodeCharacters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";

    public static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    /// A 10-character warehouse code no other test uses, because all tests share one database. It starts with "T", so
    /// it never equals a seeded code such as HN01.
    /// </summary>
    public static string UniqueWarehouseCode() =>
        "T" + string.Concat(Enumerable.Range(0, 9).Select(_ => CodeCharacters[Random.Shared.Next(CodeCharacters.Length)]));

    public static async Task<WarehouseBody> CreateWarehouseAsync(
        HttpClient admin, string? code = null, string name = "Kho thử", string city = "Hà Nội", bool isActive = true)
    {
        var response = await admin.PostAsJsonAsync("/api/admin/warehouses",
            new { code = code ?? UniqueWarehouseCode(), name, city, isActive }, Token);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<WarehouseBody>(Token)
            ?? throw new InvalidOperationException("Empty warehouse body.");
    }

    public static Task<HttpResponseMessage> PostReceiptAsync(
        HttpClient client, Guid warehouseId, params (Guid SkuId, int Quantity)[] lines) =>
        client.PostAsJsonAsync("/api/admin/stock/receipts",
            new { warehouseId, lines = lines.Select(line => new { skuId = line.SkuId, quantity = line.Quantity }) },
            Token);

    public static async Task<ReceiptBody> ReceiveAsync(
        HttpClient client, Guid warehouseId, params (Guid SkuId, int Quantity)[] lines)
    {
        var response = await PostReceiptAsync(client, warehouseId, lines);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<ReceiptBody>(Token)
            ?? throw new InvalidOperationException("Empty receipt body.");
    }

    public static Task<HttpResponseMessage> PostAdjustmentAsync(
        HttpClient client, Guid skuId, Guid warehouseId, int quantityDelta, string reason = "Stock count") =>
        client.PostAsJsonAsync("/api/admin/stock/adjustments",
            new { skuId, warehouseId, quantityDelta, reason }, Token);

    public static async Task<AdjustmentBody> ReadCreatedAdjustmentAsync(
        HttpClient client, Guid skuId, Guid warehouseId, int quantityDelta, string reason = "Stock count")
    {
        var response = await PostAdjustmentAsync(client, skuId, warehouseId, quantityDelta, reason);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<AdjustmentBody>(Token)
            ?? throw new InvalidOperationException("Empty adjustment body.");
    }

    /// <summary>GET /api/admin/stock/movements as a request string, for tests that check the status code.</summary>
    public static string LedgerUrl(Guid? skuId, Guid? warehouseId, string? cursor = null, int? pageSize = null)
    {
        string?[] query =
        [
            skuId is null ? null : $"skuId={skuId}",
            warehouseId is null ? null : $"warehouseId={warehouseId}",
            cursor is null ? null : $"cursor={Uri.EscapeDataString(cursor)}",
            pageSize is null ? null : $"pageSize={pageSize}",
        ];
        return "/api/admin/stock/movements?" + string.Join('&', query.OfType<string>());
    }

    /// <summary>One page of a stock item's ledger, newest first.</summary>
    public static async Task<LedgerPageBody> GetLedgerAsync(
        HttpClient client, Guid skuId, Guid warehouseId, string? cursor = null, int? pageSize = null)
    {
        var response = await client.GetAsync(LedgerUrl(skuId, warehouseId, cursor, pageSize), Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<LedgerPageBody>(Token)
            ?? throw new InvalidOperationException("Empty ledger body.");
    }

    /// <summary>Every movement of a stock item, newest first, read page by page through the ledger endpoint.</summary>
    public static async Task<List<LedgerItemBody>> GetWholeLedgerAsync(HttpClient client, Guid skuId, Guid warehouseId)
    {
        var items = new List<LedgerItemBody>();
        string? cursor = null;
        do
        {
            var page = await GetLedgerAsync(client, skuId, warehouseId, cursor, pageSize: 100);
            items.AddRange(page.Items);
            cursor = page.NextCursor;
        }
        while (cursor is not null);

        return items;
    }

    /// <summary>One page of the stock overview; <paramref name="query"/> is the query string without "?".</summary>
    public static async Task<OverviewPageBody> GetOverviewAsync(HttpClient client, string query = "")
    {
        var response = await client.GetAsync("/api/admin/stock?" + query, Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<OverviewPageBody>(Token)
            ?? throw new InvalidOperationException("Empty overview body.");
    }

    /// <summary>The parts of a ledger row that tests compare as one value.</summary>
    public static MovementRow Row(this LedgerItemBody movement) => new(
        movement.Type, movement.QuantityDelta, movement.OnHandAfter, movement.ReferenceType, movement.ReferenceId,
        movement.CreatedBy);

    public static async Task<WarehouseBody> GetWarehouseAsync(HttpClient client, Guid id) =>
        await client.GetFromJsonAsync<WarehouseBody>($"/api/admin/warehouses/{id}", Token)
        ?? throw new InvalidOperationException("Empty warehouse body.");

    /// <summary>A new SKU with <paramref name="units"/> on hand in a new warehouse.</summary>
    public static async Task<(Guid WarehouseId, Guid Sku)> NewStockedSkuAsync(HttpClient admin, int units)
    {
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, 1);
        await ReceiveAsync(admin, warehouseId, (skus[0], units));
        return (warehouseId, skus[0]);
    }

    /// <summary>OnHand and Reserved of the SKU in the warehouse, as the stock overview shows them.</summary>
    public static async Task<(int OnHand, int Reserved)> StockOfAsync(HttpClient admin, Guid warehouseId, Guid sku)
    {
        var item = (await GetOverviewAsync(admin, $"warehouseId={warehouseId}")).Items.Single(i => i.SkuId == sku);
        return (item.OnHand, item.Reserved);
    }
}

internal sealed record WarehouseBody(
    Guid Id, string Code, string Name, string City, bool IsActive, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

internal sealed record ReceiptBody(Guid ReceiptId, Guid WarehouseId, DateTimeOffset CreatedAt, List<ReceiptLineBody> Lines);

internal sealed record ReceiptLineBody(Guid SkuId, int Quantity, int OnHandAfter);

internal sealed record OverviewPageBody(List<OverviewItemBody> Items, int Page, int PageSize, int TotalCount);

internal sealed record OverviewItemBody(
    Guid SkuId,
    string SkuCode,
    string ProductName,
    Guid WarehouseId,
    string WarehouseCode,
    bool WarehouseIsActive,
    int OnHand,
    int Reserved,
    int Available,
    DateTimeOffset UpdatedAt);

internal sealed record LedgerPageBody(List<LedgerItemBody> Items, string? NextCursor);

internal sealed record LedgerItemBody(
    Guid Id,
    string Type,
    int QuantityDelta,
    int OnHandAfter,
    string? ReferenceType,
    Guid? ReferenceId,
    string? Reason,
    Guid CreatedBy,
    string? CreatedByName,
    DateTimeOffset CreatedAt);

internal sealed record MovementRow(
    string Type, int QuantityDelta, int OnHandAfter, string? ReferenceType, Guid? ReferenceId, Guid CreatedBy);

internal sealed record AdjustmentBody(
    Guid MovementId,
    Guid SkuId,
    Guid WarehouseId,
    int QuantityDelta,
    int OnHandAfter,
    string Reason,
    DateTimeOffset CreatedAt);

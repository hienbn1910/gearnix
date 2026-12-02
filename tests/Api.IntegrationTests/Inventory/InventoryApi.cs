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

    public static async Task<WarehouseBody> GetWarehouseAsync(HttpClient client, Guid id) =>
        await client.GetFromJsonAsync<WarehouseBody>($"/api/admin/warehouses/{id}", Token)
        ?? throw new InvalidOperationException("Empty warehouse body.");
}

internal sealed record WarehouseBody(
    Guid Id, string Code, string Name, string City, bool IsActive, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

internal sealed record ReceiptBody(Guid ReceiptId, Guid WarehouseId, DateTimeOffset CreatedAt, List<ReceiptLineBody> Lines);

internal sealed record ReceiptLineBody(Guid SkuId, int Quantity, int OnHandAfter);

internal sealed record AdjustmentBody(
    Guid MovementId,
    Guid SkuId,
    Guid WarehouseId,
    int QuantityDelta,
    int OnHandAfter,
    string Reason,
    DateTimeOffset CreatedAt);

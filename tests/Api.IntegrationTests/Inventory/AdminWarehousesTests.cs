using System.Net;
using System.Net.Http.Json;

using Gearnix.Api.IntegrationTests.Infrastructure;

using static Gearnix.Api.IntegrationTests.Inventory.InventoryApi;

namespace Gearnix.Api.IntegrationTests.Inventory;

public sealed class AdminWarehousesTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Create_ValidWarehouse_Returns201WithLocationAndNormalizedCode()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var code = UniqueWarehouseCode();

        var response = await admin.PostAsJsonAsync("/api/admin/warehouses",
            new { code = $"  {code.ToLowerInvariant()}  ", name = "  Kho Hải Phòng  ", city = "  Hải Phòng  " }, Token);
        var body = await response.Content.ReadFromJsonAsync<WarehouseBody>(Token);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(body);
        Assert.Equal($"/api/admin/warehouses/{body.Id}", response.Headers.Location?.OriginalString);
        Assert.Equal(code, body.Code);
        Assert.Equal("Kho Hải Phòng", body.Name);
        Assert.Equal("Hải Phòng", body.City);
        Assert.True(body.IsActive);
        Assert.Equal(body.CreatedAt, body.UpdatedAt);
    }

    [Fact]
    public async Task Get_ExistingWarehouse_Returns200()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var created = await CreateWarehouseAsync(admin);

        var body = await GetWarehouseAsync(admin, created.Id);

        Assert.Equal(created, body);
    }

    [Fact]
    public async Task Get_UnknownId_Returns404NotFound()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");

        var problem = await ProblemResponse.ReadAsync(
            await admin.GetAsync($"/api/admin/warehouses/{Guid.CreateVersion7()}", Token));

        Assert.Equal(HttpStatusCode.NotFound, problem.Status);
        Assert.Equal("not_found", problem.Code);
    }

    [Fact]
    public async Task Create_InvalidFields_Returns400WithCamelCaseErrorKeys()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");

        var problem = await ProblemResponse.ReadAsync(await admin.PostAsJsonAsync("/api/admin/warehouses",
            new { code = "H-1", name = "  ", city = new string('x', 101) }, Token));

        Assert.Equal(HttpStatusCode.BadRequest, problem.Status);
        Assert.Equal("validation_failed", problem.Code);
        var errors = problem.Body.GetProperty("errors");
        Assert.True(errors.TryGetProperty("code", out _), problem.RawBody);
        Assert.True(errors.TryGetProperty("name", out _), problem.RawBody);
        Assert.True(errors.TryGetProperty("city", out _), problem.RawBody);
    }

    [Fact]
    public async Task Create_CodeAlreadyUsedInAnotherCase_Returns409WarehouseCodeTaken()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var existing = await CreateWarehouseAsync(admin);

        var problem = await ProblemResponse.ReadAsync(await admin.PostAsJsonAsync("/api/admin/warehouses",
            new { code = $" {existing.Code.ToLowerInvariant()} ", name = "Kho khác", city = "Huế" }, Token));

        Assert.Equal(HttpStatusCode.Conflict, problem.Status);
        Assert.Equal("warehouse_code_taken", problem.Code);
    }
}

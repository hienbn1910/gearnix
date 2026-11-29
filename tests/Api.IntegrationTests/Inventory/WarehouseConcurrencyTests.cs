using System.Net;
using System.Net.Http.Json;

using Gearnix.Api.IntegrationTests.Infrastructure;

using static Gearnix.Api.IntegrationTests.Inventory.InventoryApi;

namespace Gearnix.Api.IntegrationTests.Inventory;

/// <summary>Many Admin requests at the same moment (Rule.md §9).</summary>
public sealed class WarehouseConcurrencyTests(PostgresFixture postgres)
{
    private const int Parallel = 20;

    [Fact]
    public async Task Create_ParallelSameCode_ExactlyOneSucceeds()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var code = UniqueWarehouseCode();

        var responses = await Task.WhenAll(Enumerable.Range(0, Parallel).Select(i => admin.PostAsJsonAsync(
            "/api/admin/warehouses", new { code, name = $"Kho {i}", city = "Hà Nội" }, Token)));
        var problems = await Task.WhenAll(responses
            .Where(response => response.StatusCode != HttpStatusCode.Created)
            .Select(ProblemResponse.ReadAsync));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
        Assert.Equal(Parallel - 1, problems.Length);
        Assert.All(problems, problem =>
        {
            Assert.Equal(HttpStatusCode.Conflict, problem.Status);
            Assert.Equal("warehouse_code_taken", problem.Code);
        });
    }
}

using Gearnix.Api.Common.Auth;
using Gearnix.Api.Common.Errors;
using Gearnix.Api.Common.Paging;
using Gearnix.Api.Modules.Inventory.Dtos;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Gearnix.Api.Modules.Inventory;

/// <summary>
/// Warehouses: Warehouse staff and Admins read them; only Admins create and edit them (Workflow.md §9).
/// Policies add up: the writes need both Staff (from the class) and Admin, which is the same as Admin alone.
/// </summary>
[ApiController]
[Route("api/admin/warehouses")]
[Authorize(Policy = Policies.Staff)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public sealed class AdminWarehousesController(WarehouseService warehouseService) : ControllerBase
{
    // Not named "page": a query key equal to the parameter name would make MVC bind "page.page" instead of "page".
    [HttpGet]
    [ProducesResponseType<PagedResponse<WarehouseResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] PageRequest paging, CancellationToken cancellationToken) =>
        Ok(await warehouseService.ListAsync(paging, cancellationToken));

    [HttpGet("{id:guid}")]
    [ProducesResponseType<WarehouseResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        var result = await warehouseService.GetAsync(id, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error);
    }

    [HttpPost]
    [Authorize(Policy = Policies.Admin)]
    [ProducesResponseType<WarehouseResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(CreateWarehouseRequest request, CancellationToken cancellationToken)
    {
        var result = await warehouseService.CreateAsync(request, cancellationToken);
        return result.IsSuccess
            ? Created($"/api/admin/warehouses/{result.Value.Id}", result.Value)
            : this.ToProblem(result.Error);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = Policies.Admin)]
    [ProducesResponseType<WarehouseResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(Guid id, UpdateWarehouseRequest request, CancellationToken cancellationToken)
    {
        var result = await warehouseService.UpdateAsync(id, request, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error);
    }
}

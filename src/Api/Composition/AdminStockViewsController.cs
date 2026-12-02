using Gearnix.Api.Common.Auth;
using Gearnix.Api.Common.Paging;
using Gearnix.Api.Composition.Dtos;
using Gearnix.Api.Modules.Inventory.Dtos;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Gearnix.Api.Composition;

/// <summary>
/// The read-only stock screens for Warehouse staff and Admins (Workflow.md §9). They show data from Inventory, Catalog
/// and Identity, so they live outside the modules (ADR 0011). The stock writes stay in Inventory's controller.
/// </summary>
[ApiController]
[Route("api/admin/stock")]
[Authorize(Policy = Policies.Staff)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public sealed class AdminStockViewsController(StockViewsService stockViews) : ControllerBase
{
    /// <summary>The stock overview: stock items with exact quantities, least available first.</summary>
    // The page parameter is not named "page": MVC would then bind "page.page" instead of "page" (see warehouses).
    [HttpGet]
    [ProducesResponseType<PagedResponse<StockOverviewItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Overview(
        [FromQuery] PageRequest paging, [FromQuery] StockOverviewFilter filter, CancellationToken cancellationToken) =>
        Ok(await stockViews.GetStockOverviewAsync(filter, paging, cancellationToken));

    /// <summary>The stock ledger of one stock item, newest first; pass <c>nextCursor</c> back as <c>cursor</c>.</summary>
    [HttpGet("movements")]
    [ProducesResponseType<KeysetResponse<StockLedgerItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Ledger([FromQuery] StockLedgerQuery query, CancellationToken cancellationToken) =>
        Ok(await stockViews.GetLedgerAsync(query, cancellationToken));
}

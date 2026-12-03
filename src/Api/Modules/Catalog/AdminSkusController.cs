using Gearnix.Api.Common.Auth;
using Gearnix.Api.Common.Paging;
using Gearnix.Api.Modules.Catalog.Dtos;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Gearnix.Api.Modules.Catalog;

/// <summary>
/// The SKU lookup for the staff screens (goods receipt form, stock overview filter). Warehouse staff may use it,
/// unlike the Admin-only product management, because they must pick SKUs to receive goods (Workflow.md §9).
/// </summary>
[ApiController]
[Route("api/admin/skus")]
[Authorize(Policy = Policies.Staff)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public sealed class AdminSkusController(ProductService productService) : ControllerBase
{
    // Not named "page": a query key equal to the parameter name would make MVC bind "page.page" instead of "page".
    [HttpGet]
    [ProducesResponseType<PagedResponse<SkuLookupItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> LookUp(
        [FromQuery] PageRequest paging, [FromQuery] SkuLookupQuery query, CancellationToken cancellationToken) =>
        Ok(await productService.LookUpSkusAsync(paging, query, cancellationToken));
}

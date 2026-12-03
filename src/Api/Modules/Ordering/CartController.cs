using Gearnix.Api.Common.Auth;
using Gearnix.Api.Common.Errors;
using Gearnix.Api.Modules.Identity;
using Gearnix.Api.Modules.Ordering.Dtos;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Gearnix.Api.Modules.Ordering;

/// <summary>
/// The signed-in Customer's own cart (Workflow.md §9). The cart is found by the caller's id, so no route names a cart
/// and nobody can reach another Customer's cart.
/// </summary>
[ApiController]
[Route("api/cart")]
[Authorize(Policy = Policies.Customer)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public sealed class CartController(CartService cartService, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<CartResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        Ok(await cartService.GetAsync(currentUser.Id, cancellationToken));

    /// <summary>Sets the quantity of a SKU in the cart (1–5), adding it if missing. Returns the updated cart.</summary>
    [HttpPut("items/{skuId:guid}")]
    [ProducesResponseType<CartResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> SetItem(Guid skuId, SetCartItemRequest request, CancellationToken cancellationToken)
    {
        var result = await cartService.SetItemAsync(currentUser.Id, skuId, request.Quantity, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error);
    }

    /// <summary>Removes a SKU from the cart; a SKU that is not in the cart is not an error. Returns the updated cart.</summary>
    [HttpDelete("items/{skuId:guid}")]
    [ProducesResponseType<CartResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RemoveItem(Guid skuId, CancellationToken cancellationToken) =>
        Ok(await cartService.RemoveItemAsync(currentUser.Id, skuId, cancellationToken));
}

using Microsoft.AspNetCore.Mvc;

namespace Gearnix.Api.Modules.Catalog.Dtos;

/// <summary>The SKU lookup's search text, bound from the query string (?q=...).</summary>
public sealed class SkuLookupQuery
{
    /// <summary>The start of a SKU code, or part of a product name; case and Vietnamese diacritics are ignored.</summary>
    /// <remarks>Bound by its explicit name, so a validation error is reported under "q" (see ProductListFilter).</remarks>
    [FromQuery(Name = "q")]
    public string? Q { get; init; }
}

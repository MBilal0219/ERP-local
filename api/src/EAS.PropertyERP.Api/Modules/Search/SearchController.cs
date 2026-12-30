using EAS.PropertyERP.Api.Filters;
using EAS.PropertyERP.Modules.Search;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Search;

/// <summary>The top bar's record search. Open to every member: each kind of record is filtered by the member's own permissions.</summary>
[ApiController]
[Route("api/search")]
public sealed class SearchController(SearchService search) : ControllerBase
{
    /// <summary>
    /// q: a number, name, phone, SKU or barcode (a scanned invoice QR line works too); may be empty when a filter is set.
    /// kind: one group only. status: Draft, Posted, Cancelled. due: Unpaid, Overdue. mine: made by me. min/max: amount.
    /// </summary>
    [HttpGet]
    [AllowAnyTenantUser]
    public Task<SearchResult> Search(
        [FromQuery] string? q, [FromQuery] string? kind, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] string? status,
        [FromQuery] string? due, [FromQuery] bool mine = false, [FromQuery] decimal? min = null, [FromQuery] decimal? max = null,
        [FromQuery] int take = 5, CancellationToken ct = default) =>
        search.SearchAsync(new SearchFilter(q, kind, from, to, status, due is "Unpaid" or "Overdue" ? due : null, mine, min, max, take), ct);
}

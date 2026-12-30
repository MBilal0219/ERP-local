using EAS.PropertyERP.Api.Filters;
using EAS.PropertyERP.Modules.Search;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Search;

/// <summary>The top bar's record search. Open to every member: each kind of record is filtered by the member's own permissions.</summary>
[ApiController]
[Route("api/search")]
public sealed class SearchController(SearchService search) : ControllerBase
{
    /// <summary>q: a number, name, phone, SKU or barcode (a scanned invoice QR line works too). kind: one group only, for "show all".</summary>
    [HttpGet]
    [AllowAnyTenantUser]
    public Task<SearchResult> Search([FromQuery] string? q, [FromQuery] string? kind, [FromQuery] int take = 5, CancellationToken ct = default) =>
        search.SearchAsync(q, kind, take, ct);
}

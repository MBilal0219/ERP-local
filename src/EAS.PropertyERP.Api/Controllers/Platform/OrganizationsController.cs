using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Modules.Platform;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Controllers.Platform;

/// <summary>Customer organizations (companies that own tenants). Platform tokens only.</summary>
[ApiController]
[Route("api/platform/organizations")]
[Authorize(Policy = AuthPolicies.PlatformAdmin)]
public sealed class OrganizationsController(OrganizationService organizations) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<OrganizationListItem>> List([FromQuery] OrganizationListQuery q, CancellationToken ct) =>
        organizations.ListAsync(q.Search, new PageRequest(q.Page, q.PageSize), ct);

    [HttpPost]
    public async Task<IActionResult> Create(SaveOrganizationRequest body, CancellationToken ct)
    {
        var id = await organizations.CreateAsync(body.ToCommand(), ct);
        return StatusCode(201, await organizations.GetAsync(id, ct));
    }

    [HttpGet("{id:guid}")]
    public Task<OrganizationDetails> Get(Guid id, CancellationToken ct) => organizations.GetAsync(id, ct);

    [HttpPut("{id:guid}")]
    public async Task<OrganizationDetails> Update(Guid id, SaveOrganizationRequest body, CancellationToken ct)
    {
        await organizations.UpdateAsync(id, body.ToCommand(), ct);
        return await organizations.GetAsync(id, ct);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await organizations.DeleteAsync(id, ct);
        return NoContent();
    }
}

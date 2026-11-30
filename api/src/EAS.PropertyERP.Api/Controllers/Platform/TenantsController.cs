using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Platform;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Controllers.Platform;

/// <summary>M01 §6 — EAS super-admin endpoints. Platform tokens only; tenant tokens get 403 in the middleware.</summary>
[ApiController]
[Route("api/platform")]
[Authorize(Policy = AuthPolicies.PlatformAdmin)]
public sealed class TenantsController(TenantAdminService tenants, ProvisioningService provisioning, ICurrentUser current) : ControllerBase
{
    [HttpGet("tenants")]
    public Task<PagedResult<TenantListItem>> List([FromQuery] TenantListQuery q, CancellationToken ct) =>
        tenants.ListAsync(q.Search, q.Status, q.OrganizationId, new PageRequest(q.Page, q.PageSize), ct);

    [HttpPost("tenants")]
    public async Task<IActionResult> Create(CreateTenantRequest body, CancellationToken ct)
    {
        var limits = body.Limits?.ToLimits() ?? new TenantLimits(null, null, null, null, null);
        var id = await provisioning.CreateTenantAsync(
            new CreateTenantCommand(body.OrganizationId, body.Name, body.Code, body.OwnerEmail, body.OwnerFullName, limits, body.Modules, body.OwnerPassword), current.RequireUserId(), ct);
        return StatusCode(201, await tenants.GetAsync(id, ct));
    }

    [HttpGet("tenants/{id:guid}")]
    public Task<TenantDetails> Get(Guid id, CancellationToken ct) => tenants.GetAsync(id, ct);

    [HttpPut("tenants/{id:guid}")]
    public async Task<TenantDetails> Update(Guid id, UpdateTenantRequest body, CancellationToken ct)
    {
        await tenants.UpdateAsync(id, new UpdateTenantCommand(body.OrganizationId, body.Name, body.Limits?.ToLimits() ?? new TenantLimits(null, null, null, null, null)), ct);
        return await tenants.GetAsync(id, ct);
    }

    [HttpDelete("tenants/{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await tenants.DeleteAsync(id, ct);
        return NoContent();
    }

    [HttpPost("tenants/{id:guid}/suspend")]
    public async Task<TenantDetails> Suspend(Guid id, SuspendTenantRequest body, CancellationToken ct)
    {
        await tenants.SuspendAsync(id, body.Reason, ct);
        return await tenants.GetAsync(id, ct);
    }

    [HttpPost("tenants/{id:guid}/reactivate")]
    public async Task<TenantDetails> Reactivate(Guid id, CancellationToken ct)
    {
        await tenants.ReactivateAsync(id, ct);
        return await tenants.GetAsync(id, ct);
    }

    [HttpPost("tenants/{id:guid}/owner/resend-invite")]
    public async Task<IActionResult> ResendOwnerInvite(Guid id, CancellationToken ct)
    {
        await tenants.ResendOwnerInviteAsync(id, ct);
        return NoContent();
    }

    [HttpPost("tenants/{id:guid}/owner/reset-access")]
    public async Task<IActionResult> ResetOwnerAccess(Guid id, CancellationToken ct)
    {
        await tenants.ResetOwnerAccessAsync(id, ct);
        return NoContent();
    }

    [HttpGet("audit")]
    public Task<PagedResult<PlatformAuditItem>> Audit([FromQuery] PlatformAuditQuery q, CancellationToken ct) =>
        tenants.AuditAsync(q.TenantId, q.Action, new PageRequest(q.Page, q.PageSize), ct);

    /// <summary>Opens a 30-minute Hangfire dashboard session (cookie scoped to /jobs). See JobsDashboardCookie.</summary>
    [HttpPost("jobs-session")]
    public IActionResult JobsSession()
    {
        JobsDashboardCookie.Issue(HttpContext, current.RequireUserId(), current.TokenVersion ?? -1);
        return NoContent();
    }
}

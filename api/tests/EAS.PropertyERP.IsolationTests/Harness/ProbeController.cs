using EAS.PropertyERP.Api.Filters;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.IsolationTests.Harness;

/// <summary>
/// TEST-ONLY tenant endpoint (registered by ApiFactory, never in the app). Stands in for real tenant
/// endpoints until M03/M04 exist: reports the resolved tenant and what tenant data is visible.
/// </summary>
[ApiController]
[Route("api/test-probe")]
[AllowAnyTenantUser]
public sealed class ProbeController(AppDbContext db, ITenantContext tenant) : ControllerBase
{
    [HttpGet]
    public async Task<object> Get()
    {
        var tenantIds = await db.AuditLogs.Select(a => a.TenantId).Distinct().ToListAsync();
        return new { tenantId = tenant.TenantId, visibleTenantIds = tenantIds };
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id)
    {
        var row = await db.AuditLogs.FirstOrDefaultAsync(a => a.Id == id);
        return row is null ? NotFound() : Ok(new { row.Id, row.TenantId });
    }
}

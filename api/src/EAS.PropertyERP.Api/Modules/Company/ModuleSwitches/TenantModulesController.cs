using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Modules.Company.ModuleSwitches;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Company.ModuleSwitches;

public sealed record SetModuleRequest(bool Enabled);

/// <summary>ERP module 02 §1 — super admin switches modules on and off per tenant.</summary>
[ApiController]
[Route("api/platform/tenants/{tenantId:guid}/modules")]
[Authorize(Policy = AuthPolicies.PlatformAdmin)]
public sealed class TenantModulesController(ModuleSwitchService modules) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<ModuleSwitch>> List(Guid tenantId, CancellationToken ct) => modules.ListAsync(tenantId, ct);

    [HttpPut("{code}")]
    public async Task<IReadOnlyList<ModuleSwitch>> Set(Guid tenantId, string code, SetModuleRequest body, CancellationToken ct)
    {
        await modules.SetAsync(tenantId, code, body.Enabled, ct);
        return await modules.ListAsync(tenantId, ct);
    }
}

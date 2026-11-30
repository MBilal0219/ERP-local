using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Accounts.Mappings;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Accounts.Mappings;

public sealed record SetMappingRequest(Guid AccountId);

/// <summary>ERP module 03 — which account each automatic posting uses.</summary>
[ApiController]
[Route("api/accounts/mappings")]
[RequireModule(ErpModules.Accounts)]
public sealed class AccountMappingsController(AccountMappingService mappings) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.Accounts.View)]
    public Task<IReadOnlyList<AccountMappingItem>> List(CancellationToken ct) => mappings.ListAsync(ct);

    [HttpPut("{key}")]
    [HasPermission(Permissions.Accounts.Manage)]
    public async Task<IReadOnlyList<AccountMappingItem>> Set(string key, SetMappingRequest body, CancellationToken ct)
    {
        await mappings.SetAsync(key, body.AccountId, ct);
        return await mappings.ListAsync(ct);
    }
}

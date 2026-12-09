using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Accounts.CashBank;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Accounts.CashBank;

/// <param name="AccountId">Null clears the branch's default.</param>
public sealed record SetDefaultCashRequest(Guid? AccountId);

/// <summary>ERP module 04 — cash boxes and bank accounts in one place, and each branch's default cash account.</summary>
[ApiController]
[Route("api/accounts/cash-bank")]
[RequireModule(ErpModules.Accounts)]
public sealed class CashBankController(CashBankService cashBank) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.Accounts.View)]
    public Task<CashBankOverview> Overview(CancellationToken ct) => cashBank.OverviewAsync(ct);

    [HttpPut("branches/{branchId:guid}/default-cash")]
    [HasPermission(Permissions.Accounts.Manage)]
    public async Task<CashBankOverview> SetDefaultCash(Guid branchId, SetDefaultCashRequest body, CancellationToken ct)
    {
        await cashBank.SetDefaultCashAsync(branchId, body.AccountId, ct);
        return await cashBank.OverviewAsync(ct);
    }
}

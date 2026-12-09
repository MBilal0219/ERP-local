using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Modules.Accounts;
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
public sealed class CashBankController(CashBankService cashBank, CashBookService book, IClock clock) : ControllerBase
{
    /// <summary>Cash book (kind=Cash) or bank book (kind=Bank) of every account of that kind, or one; this month by default.</summary>
    [HttpGet("book")]
    [HasPermission(Permissions.AccountReports.View)]
    public Task<CashBook> Book([FromQuery] AccountType kind, [FromQuery] Guid? accountId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct)
    {
        var today = BusinessDate.Of(clock.UtcNow);
        return book.GetAsync(kind, accountId, from ?? new DateOnly(today.Year, today.Month, 1), to ?? today, ct);
    }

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

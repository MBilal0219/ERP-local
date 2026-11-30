using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Accounts.Fiscal;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Accounts.Fiscal;

public sealed record CreateFiscalYearRequest(bool Previous = false);
public sealed record SetClosedRequest(bool Closed);
public sealed record SetLockedRequest(bool Locked);

/// <summary>ERP module 03 — financial years, month locks and year closing.</summary>
[ApiController]
[Route("api/accounts/fiscal-years")]
[RequireModule(ErpModules.Accounts)]
public sealed class FiscalYearsController(FiscalService fiscal) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.Accounts.View)]
    public Task<IReadOnlyList<FiscalYearItem>> List(CancellationToken ct) => fiscal.ListAsync(ct);

    [HttpPost]
    [HasPermission(Permissions.Periods.Manage)]
    public async Task<IActionResult> Create(CreateFiscalYearRequest body, CancellationToken ct)
    {
        await fiscal.CreateAsync(body.Previous, ct);
        return StatusCode(201, await fiscal.ListAsync(ct));
    }

    [HttpPut("{id:guid}/closed")]
    [HasPermission(Permissions.Periods.Manage)]
    public async Task<IReadOnlyList<FiscalYearItem>> SetClosed(Guid id, SetClosedRequest body, CancellationToken ct)
    {
        await fiscal.SetYearAsync(id, body.Closed, ct);
        return await fiscal.ListAsync(ct);
    }

    [HttpPut("periods/{id:guid}/locked")]
    [HasPermission(Permissions.Periods.Manage)]
    public async Task<IReadOnlyList<FiscalYearItem>> SetLocked(Guid id, SetLockedRequest body, CancellationToken ct)
    {
        await fiscal.SetPeriodAsync(id, body.Locked, ct);
        return await fiscal.ListAsync(ct);
    }
}

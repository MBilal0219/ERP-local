using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Accounts;
using EAS.PropertyERP.Modules.Accounts.Reports;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Accounts.Reports;

/// <summary>ERP module 03 — ledgers and financial statements, always computed from the ledger lines.</summary>
[ApiController]
[Route("api/accounts")]
[RequireModule(ErpModules.Accounts)]
public sealed class AccountReportsController(LedgerService ledger, StatementService statements, IClock clock) : ControllerBase
{
    [HttpGet("ledger/{accountId:guid}")]
    [HasPermission(Permissions.AccountReports.View)]
    public Task<LedgerView> Ledger(Guid accountId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct)
    {
        var (start, end) = Range(from, to);
        return ledger.GetAsync(accountId, start, end, ct);
    }

    [HttpGet("reports/trial-balance")]
    [HasPermission(Permissions.AccountReports.View)]
    public Task<TrialBalance> TrialBalance([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] bool includeZero, CancellationToken ct)
    {
        var (start, end) = Range(from, to);
        return statements.TrialBalanceAsync(start, end, includeZero, ct);
    }

    [HttpGet("reports/profit-and-loss")]
    [HasPermission(Permissions.AccountReports.View)]
    public Task<ProfitAndLoss> ProfitAndLoss([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct)
    {
        var (start, end) = Range(from, to);
        return statements.ProfitAndLossAsync(start, end, ct);
    }

    [HttpGet("reports/balance-sheet")]
    [HasPermission(Permissions.AccountReports.View)]
    public Task<BalanceSheet> BalanceSheet([FromQuery] DateOnly? asOf, CancellationToken ct) => statements.BalanceSheetAsync(asOf ?? Today, ct);

    [HttpGet("reports/summary")]
    [HasPermission(Permissions.AccountReports.View)]
    public Task<AccountsSummary> Summary(CancellationToken ct) => statements.SummaryAsync(ct);

    [HttpGet("reports/dashboard")]
    [HasPermission(Permissions.AccountReports.View)]
    public Task<AccountsDashboard> Dashboard([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct)
    {
        var (start, end) = Range(from, to);
        return statements.DashboardAsync(start, end, ct);
    }

    private DateOnly Today => BusinessDate.Of(clock.UtcNow);

    /// <summary>Default: this month so far.</summary>
    private (DateOnly From, DateOnly To) Range(DateOnly? from, DateOnly? to)
    {
        var end = to ?? Today;
        var start = from ?? new DateOnly(end.Year, end.Month, 1);
        if (start > end) throw ProblemException.BadRequest("date_range_invalid", "The start date is after the end date.");
        return (start, end);
    }
}

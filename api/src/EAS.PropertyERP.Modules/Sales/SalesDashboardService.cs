using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Sales;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Sales;

/// <summary>
/// The sales part of the dashboard: posted invoices and returns in the period (and the period before it), in the caller's
/// visible branches. Total: the bills' totals net of what came back (return lines and returns), with tax and freight.
/// Returns: what the period's returns credited. Drafts: held / unposted invoices, any date.
/// </summary>
public sealed record SalesDashboard(
    DateOnly From, DateOnly To, decimal Total, int Count, decimal Returns, int ReturnCount,
    DateOnly PreviousFrom, DateOnly PreviousTo, decimal PreviousTotal, int Drafts);

public sealed class SalesDashboardService(AppDbContext db, IBranchScope branches)
{
    public async Task<SalesDashboard> GetAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var visible = (await branches.GetAsync(ct)).VisibleIds;
        var period = new ReportPeriod(from, to);
        var posted = await db.SaleInvoices.AsNoTracking()
            .Where(s => visible.Contains(s.BranchId) && s.Status == SaleStatus.Posted && s.Date >= period.PreviousFrom && s.Date <= to)
            .Select(s => new { s.Date, s.Kind, s.Total })
            .ToListAsync(ct);
        var now = posted.Where(s => s.Date >= from).ToList();
        var before = posted.Where(s => s.Date <= period.PreviousTo).ToList();
        var returns = now.Where(s => s.Kind == SaleKind.Return).ToList();
        var drafts = await db.SaleInvoices.AsNoTracking().CountAsync(s => visible.Contains(s.BranchId) && s.Status == SaleStatus.Draft, ct);
        return new SalesDashboard(from, to, now.Sum(s => s.Total), now.Count(s => s.Kind == SaleKind.Invoice), -returns.Sum(s => s.Total), returns.Count,
            period.PreviousFrom, period.PreviousTo, before.Sum(s => s.Total), drafts);
    }
}

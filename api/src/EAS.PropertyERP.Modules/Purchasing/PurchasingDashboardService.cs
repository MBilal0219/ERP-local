using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Purchasing;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Purchasing;

public sealed record PurchaseMonth(DateOnly Month, decimal Total, int Count);

public sealed record PurchaseVendorTotal(Guid PartyId, string Name, decimal Total, int Count);

public sealed record PurchaseBranchTotal(Guid BranchId, string Name, decimal Total, int Count);

/// <summary>A vendor with bills past their due date.</summary>
public sealed record OverdueVendor(Guid PartyId, string Name, Guid AccountId, decimal Overdue, DateOnly? OldestDue);

/// <summary>
/// The purchasing part of the dashboard. Purchases: posted ones in the period (and the period before it), in the
/// caller's visible branches. Payables: as on the Payables page on the period's last day (every branch the caller may see).
/// </summary>
public sealed record PurchasingDashboard(
    DateOnly From, DateOnly To, decimal Total, int Count, DateOnly PreviousFrom, DateOnly PreviousTo, decimal PreviousTotal,
    int Drafts, decimal DraftsValue, decimal Payable, decimal Overdue, decimal Advances,
    IReadOnlyList<PurchaseMonth> Months, IReadOnlyList<PurchaseVendorTotal> TopVendors, IReadOnlyList<PurchaseBranchTotal> Branches,
    IReadOnlyList<OverdueVendor> OverdueVendors);

public sealed class PurchasingDashboardService(AppDbContext db, IBranchScope branches, PayablesService payables)
{
    private const int Months = 6, Top = 5;

    public async Task<PurchasingDashboard> GetAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var visible = (await branches.GetAsync(ct)).VisibleIds;
        var period = new ReportPeriod(from, to);
        var months = period.TrendMonths(Months);
        var earliest = months[0] < period.PreviousFrom ? months[0] : period.PreviousFrom;

        var posted = await db.Purchases.AsNoTracking()
            .Where(p => visible.Contains(p.BranchId) && p.Status == PurchaseStatus.Posted && p.Kind != PurchaseKind.Grn && p.Date >= earliest && p.Date <= to)   // a GRN's money comes with its bill
            .Select(p => new { p.BranchId, p.VendorPartyId, p.Date, Total = p.Kind == PurchaseKind.Return ? -p.Total : p.Total })   // net of returns; counts are documents
            .ToListAsync(ct);
        var inPeriod = posted.Where(p => p.Date >= from).ToList();
        var before = posted.Where(p => p.Date >= period.PreviousFrom && p.Date <= period.PreviousTo).ToList();

        var drafts = await db.Purchases.AsNoTracking()
            .Where(p => visible.Contains(p.BranchId) && p.Status == PurchaseStatus.Draft)
            .GroupBy(p => 1).Select(g => new { Count = g.Count(), Value = g.Sum(p => p.Total) })
            .FirstOrDefaultAsync(ct);

        var vendorIds = inPeriod.Select(p => p.VendorPartyId).Distinct().ToList();
        var vendorNames = await db.Parties.AsNoTracking().Where(p => vendorIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name, ct);
        var topVendors = inPeriod.GroupBy(p => p.VendorPartyId)
            .Select(g => new PurchaseVendorTotal(g.Key, vendorNames.GetValueOrDefault(g.Key) ?? "—", g.Sum(p => p.Total), g.Count()))
            .OrderByDescending(v => v.Total).Take(Top).ToList();

        var branchNames = await db.Branches.AsNoTracking().Where(b => visible.Contains(b.Id)).OrderBy(b => b.Name)
            .Select(b => new { b.Id, b.Name }).ToListAsync(ct);
        var perBranch = branchNames.Select(b =>
        {
            var mine = inPeriod.Where(p => p.BranchId == b.Id).ToList();
            return new PurchaseBranchTotal(b.Id, b.Name, mine.Sum(p => p.Total), mine.Count);
        }).ToList();

        var ageing = await payables.AgeingAsync(to, null, ct);
        var overdueVendors = ageing.Rows
            .Select(r => new OverdueVendor(r.PartyId, r.Name, r.AccountId, r.Days1To30 + r.Days31To60 + r.Days61To90 + r.Over90, r.OldestDue))
            .Where(v => v.Overdue > 0)
            .OrderByDescending(v => v.Overdue)
            .ToList();

        return new PurchasingDashboard(from, to, inPeriod.Sum(p => p.Total), inPeriod.Count, period.PreviousFrom, period.PreviousTo, before.Sum(p => p.Total),
            drafts?.Count ?? 0, drafts?.Value ?? 0, ageing.Total, overdueVendors.Sum(v => v.Overdue), ageing.Advances,
            months.Select(m =>
            {
                var mine = posted.Where(p => p.Date.Year == m.Year && p.Date.Month == m.Month).ToList();
                return new PurchaseMonth(m, mine.Sum(p => p.Total), mine.Count);
            }).ToList(),
            topVendors, perBranch, overdueVendors.Take(Top).ToList());
    }
}

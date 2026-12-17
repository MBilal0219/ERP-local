using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Stock;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Stock.Reports;

/// <summary>What a store holds now (cost value) and how many products.</summary>
public sealed record StockDashboardStore(Guid StoreId, string Name, Guid BranchId, string BranchName, StoreKind Kind, decimal Value, int Products);

public sealed record StockDashboardType(ProductType Type, decimal Value);

/// <summary>A product at or below its reorder level (Qty 0 or less = out of stock). Qty in the base unit.</summary>
public sealed record StockLowItem(Guid ProductId, string Sku, string Name, string Unit, decimal Qty, decimal ReorderLevel);

/// <summary>Stock value that came in and went out in one month.</summary>
public sealed record StockFlowMonth(DateOnly Month, decimal In, decimal Out);

/// <summary>Movements of one kind in the period (GRN, transfer out, count …): value in, value out and how many documents.</summary>
public sealed record StockFlowKind(string DocType, decimal ValueIn, decimal ValueOut, int Documents);

public sealed record StockRecentDocument(Guid Id, string DocNo, StockDocumentKind Kind, DateOnly Date, string StoreName, string? ToStoreName, decimal Value);

/// <summary>
/// The stock part of the dashboard: what the stores hold now, what is low, and what moved in the period.
/// Scope: the caller's visible branches (top-bar branch), narrowed to one store when asked.
/// </summary>
public sealed record StockDashboard(
    DateOnly From, DateOnly To, Guid? StoreId, decimal TotalValue, decimal ValueIn, decimal ValueOut, int LowCount, int OutCount,
    IReadOnlyList<StockDashboardStore> Stores, IReadOnlyList<StockDashboardType> Types, IReadOnlyList<StockLowItem> Low,
    IReadOnlyList<StockFlowKind> Flows, IReadOnlyList<StockFlowMonth> Months, IReadOnlyList<StockRecentDocument> Recent);

public sealed class StockDashboardService(AppDbContext db, IBranchScope branches)
{
    private const int TopLow = 8, Months = 6, RecentCount = 6;

    public async Task<StockDashboard> GetAsync(DateOnly from, DateOnly to, Guid? storeId, CancellationToken ct = default)
    {
        var visible = (await branches.GetAsync(ct)).VisibleIds;
        var stores = await (from s in db.Stores.AsNoTracking()
                            join b in db.Branches on s.BranchId equals b.Id
                            where visible.Contains(s.BranchId)
                            orderby b.Name, s.SortOrder, s.Name
                            select new { s.Id, s.Name, s.Kind, s.IsActive, s.BranchId, Branch = b.Name }).ToListAsync(ct);
        // A store outside the caller's branches is answered like one that does not exist.
        if (storeId is { } sid && stores.All(s => s.Id != sid))
            throw ProblemException.NotFound(StockErrors.StoreNotFound, "Store not found.");

        var rows = db.StockLedger.AsNoTracking().Where(l => visible.Contains(l.BranchId));
        if (storeId is { } only) rows = rows.Where(l => l.StoreId == only);

        // Now: per product and store, up to the period's end.
        var held = await rows.Where(l => l.Date <= to)
            .GroupBy(l => new { l.ProductId, l.StoreId })
            .Select(g => new { g.Key.ProductId, g.Key.StoreId, Qty = g.Sum(l => l.QtyIn - l.QtyOut), Value = g.Sum(l => l.ValueIn - l.ValueOut) })
            .ToListAsync(ct);

        var storeRows = stores
            .Where(s => storeId is null || s.Id == storeId)
            .Select(s =>
            {
                var mine = held.Where(h => h.StoreId == s.Id).ToList();
                return new { s.IsActive, Row = new StockDashboardStore(s.Id, s.Name, s.BranchId, s.Branch, s.Kind, mine.Sum(h => h.Value), mine.Count(h => h.Qty > 0)) };
            })
            .Where(s => s.IsActive || s.Row.Value != 0)
            .Select(s => s.Row)
            .ToList();

        var productIds = held.Select(h => h.ProductId).Distinct().ToList();
        var products = await (from p in db.Products.AsNoTracking()
                              join u in db.MeasureUnits on p.BaseUnitId equals u.Id
                              where productIds.Contains(p.Id) || (storeId == null && p.IsActive && p.ReorderLevel != null)
                              select new { p.Id, p.Sku, p.Name, p.Type, p.IsActive, p.ReorderLevel, Unit = u.Code }).ToListAsync(ct);
        var perProduct = held.GroupBy(h => h.ProductId).ToDictionary(g => g.Key, g => (Qty: g.Sum(h => h.Qty), Value: g.Sum(h => h.Value)));

        var types = products.Where(p => perProduct.ContainsKey(p.Id))
            .GroupBy(p => p.Type)
            .Select(g => new StockDashboardType(g.Key, g.Sum(p => perProduct[p.Id].Value)))
            .Where(t => t.Value != 0)
            .OrderByDescending(t => t.Value)
            .ToList();

        // Low: at or under the reorder level. One store asked for: only products that store has ever held.
        var low = products.Where(p => p.IsActive && p.ReorderLevel is { } r && perProduct.GetValueOrDefault(p.Id).Qty <= r)
            .Select(p => new StockLowItem(p.Id, p.Sku, p.Name, p.Unit, perProduct.GetValueOrDefault(p.Id).Qty, p.ReorderLevel!.Value))
            .OrderBy(x => x.Qty > 0).ThenBy(x => x.ReorderLevel == 0 ? 1 : x.Qty / x.ReorderLevel).ThenBy(x => x.Name)
            .ToList();

        // Movements in the period, by kind.
        var flows = await rows.Where(l => l.Date >= from && l.Date <= to)
            .GroupBy(l => l.DocType)
            .Select(g => new { DocType = g.Key, In = g.Sum(l => l.ValueIn), Out = g.Sum(l => l.ValueOut), Docs = g.Select(l => l.DocId).Distinct().Count() })
            .ToListAsync(ct);

        var period = new ReportPeriod(from, to);
        var months = period.TrendMonths(Months);
        var monthly = await rows.Where(l => l.Date >= months[0] && l.Date <= to)
            .GroupBy(l => new { l.Date.Year, l.Date.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, In = g.Sum(l => l.ValueIn), Out = g.Sum(l => l.ValueOut) })
            .ToListAsync(ct);

        var docs = db.StockDocuments.AsNoTracking().Where(d => visible.Contains(d.BranchId) && d.Date <= to);
        if (storeId is { } ds) docs = docs.Where(d => d.StoreId == ds || d.ToStoreId == ds);
        var recent = await (from d in docs
                            join s in db.Stores on d.StoreId equals s.Id
                            join t in db.Stores on d.ToStoreId equals t.Id into tt
                            from t in tt.DefaultIfEmpty()
                            orderby d.Date descending, d.CreatedAt descending
                            select new StockRecentDocument(d.Id, d.DocNo, d.Kind, d.Date, s.Name, t == null ? null : t.Name, d.Value))
            .Take(RecentCount).ToListAsync(ct);

        return new StockDashboard(from, to, storeId, storeRows.Sum(s => s.Value),
            flows.Sum(f => f.In), flows.Sum(f => f.Out), low.Count, low.Count(x => x.Qty <= 0),
            storeRows, types, low.Take(TopLow).ToList(),
            flows.Select(f => new StockFlowKind(f.DocType, f.In, f.Out, f.Docs)).OrderByDescending(f => f.ValueIn + f.ValueOut).ToList(),
            months.Select(m =>
            {
                var r = monthly.FirstOrDefault(x => x.Year == m.Year && x.Month == m.Month);
                return new StockFlowMonth(m, r?.In ?? 0, r?.Out ?? 0);
            }).ToList(),
            recent);
    }
}

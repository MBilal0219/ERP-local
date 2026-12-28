using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Purchasing;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts;
using EAS.PropertyERP.Modules.Company.Series;
using EAS.PropertyERP.Modules.Products.Items;
using EAS.PropertyERP.Modules.Products.Variants;
using EAS.PropertyERP.Modules.Stock;
using EAS.PropertyERP.Modules.Stock.Stores;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Purchasing;

public sealed record PurchaseOrderLineInput(Guid ProductId, Guid ProductUnitId, decimal Qty, decimal Rate, Guid? VariantId = null, string? Notes = null);

public sealed record SavePurchaseOrderCommand(
    Guid VendorPartyId, Guid StoreId, DateOnly Date, DateOnly? ExpectedDate, string? Notes, IReadOnlyList<PurchaseOrderLineInput> Lines);

/// <param name="Received">Share of the order's value received so far, 0–1 (a line counts up to what was ordered).</param>
public sealed record PurchaseOrderListItem(
    Guid Id, string OrderNo, PurchaseOrderStatus Status, DateOnly Date, DateOnly? ExpectedDate, Guid VendorPartyId, string VendorName, Guid BranchId,
    string StoreName, int LineCount, decimal Total, decimal Received);

/// <param name="ReceivedQty">In the line's unit, from posted receipts (GRNs and direct purchases) against the line.</param>
public sealed record PurchaseOrderLineItem(
    Guid Id, int LineNo, Guid ProductId, string Sku, string ProductName, Guid VariantId, string VariantSku, string? VariantName, Guid ProductUnitId,
    string UnitCode, decimal Qty, decimal Factor, decimal BaseQty, string BaseUnitCode, decimal Rate, decimal Amount, string? Notes,
    decimal ReceivedQty, decimal RemainingQty);

/// <param name="CanChange">Nothing received or being received on it yet (no GRN, not even a draft): it can be edited or deleted.</param>
public sealed record PurchaseOrderDetail(
    Guid Id, string OrderNo, PurchaseOrderStatus Status, DateOnly Date, DateOnly? ExpectedDate, Guid VendorPartyId, string VendorName,
    Guid BranchId, string BranchName, Guid StoreId, string StoreName, string? Notes, decimal Total, decimal Received, bool CanChange,
    DateTimeOffset CreatedAt, IReadOnlyList<PurchaseOrderLineItem> Lines, IReadOnlyList<PurchaseOrderReceipt> Receipts);

/// <summary>A GRN or purchase that receives on the order.</summary>
public sealed record PurchaseOrderReceipt(Guid Id, string? PurchaseNo, PurchaseKind Kind, PurchaseStatus Status, DateOnly Date);

/// <summary>
/// Purchase orders (module 08): what was ordered from a vendor, numbered when saved. No stock and no voucher: GRNs receive
/// against the lines and what is still to come is worked out from them. Edited or deleted only while no GRN names it;
/// closed when the rest is not wanted (and opened again if it is).
/// </summary>
public sealed class PurchaseOrderService(
    AppDbContext db, ITenantContext tenant, IBranchScope branches, StoreService stores, ProductService products, SeriesService series,
    IAuditLogger audit, IClock clock)
{
    public const int MaxLines = 300;

    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid ActorId => tenant.UserId ?? Guid.Empty;

    public async Task<IReadOnlyList<PurchaseOrderListItem>> ListAsync(PurchaseOrderStatus? status, Guid? vendorPartyId, CancellationToken ct = default)
    {
        var visible = (await branches.GetAsync(ct)).VisibleIds;
        var query = db.PurchaseOrders.AsNoTracking().Where(o => visible.Contains(o.BranchId));
        if (status is { } s) query = query.Where(o => o.Status == s);
        if (vendorPartyId is { } v) query = query.Where(o => o.VendorPartyId == v);
        var rows = await (from o in query
                          join party in db.Parties on o.VendorPartyId equals party.Id
                          join st in db.Stores on o.StoreId equals st.Id
                          orderby o.Date descending, o.Number descending
                          select new { o, VendorName = party.Name, StoreName = st.Name, Lines = o.Lines.Count }).Take(1000).ToListAsync(ct);
        var received = await ReceivedShareAsync(rows.Select(r => r.o.Id).ToList(), ct);
        return rows.Select(r => new PurchaseOrderListItem(r.o.Id, r.o.OrderNo, r.o.Status, r.o.Date, r.o.ExpectedDate, r.o.VendorPartyId, r.VendorName,
            r.o.BranchId, r.StoreName, r.Lines, r.o.Total, received.GetValueOrDefault(r.o.Id))).ToList();
    }

    public async Task<PurchaseOrderDetail> GetAsync(Guid id, CancellationToken ct = default)
    {
        var o = await db.PurchaseOrders.AsNoTracking().Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NotFound();
        if (!(await branches.GetAsync(ct)).Allows(o.BranchId)) throw NotFound();
        var vendorName = await db.Parties.Where(x => x.Id == o.VendorPartyId).Select(x => x.Name).FirstAsync(ct);
        var storeName = await db.Stores.Where(s => s.Id == o.StoreId).Select(s => s.Name).FirstAsync(ct);
        var branchName = await db.Branches.Where(b => b.Id == o.BranchId).Select(b => b.Name).FirstAsync(ct);

        var productIds = o.Lines.Select(l => l.ProductId).Distinct().ToList();
        var productRows = await (from pr in db.Products.AsNoTracking()
                                 join u in db.MeasureUnits on pr.BaseUnitId equals u.Id
                                 where productIds.Contains(pr.Id)
                                 select new { pr.Id, pr.Sku, pr.Name, BaseCode = u.Code }).ToDictionaryAsync(x => x.Id, ct);
        var unitIds = o.Lines.Select(l => l.ProductUnitId).Distinct().ToList();
        var unitCodes = await (from pu in db.ProductUnits.AsNoTracking()
                               join mu in db.MeasureUnits on pu.UnitId equals mu.Id into muj
                               from mu in muj.DefaultIfEmpty()
                               where unitIds.Contains(pu.Id)
                               select new { pu.Id, Code = pu.PackName ?? mu!.Code }).ToDictionaryAsync(u => u.Id, u => u.Code, ct);
        var variants = await db.VariantLabelsAsync(o.Lines.Select(l => l.VariantId), ct);
        var received = await ReceivedBaseAsync([o.Id], ct);

        var lines = o.Lines.OrderBy(l => l.LineNo).Select(l =>
        {
            var pr = productRows[l.ProductId];
            var v = variants[l.VariantId];
            var got = Math.Round(received.GetValueOrDefault(l.Id) / l.Factor, 3);
            return new PurchaseOrderLineItem(l.Id, l.LineNo, l.ProductId, pr.Sku, pr.Name, v.Id, v.Sku, v.Name, l.ProductUnitId,
                unitCodes.GetValueOrDefault(l.ProductUnitId, "?"), l.Qty, l.Factor, l.BaseQty, pr.BaseCode, l.Rate, l.Amount, l.Notes, got, Math.Max(0, l.Qty - got));
        }).ToList();

        var lineIds = o.Lines.Select(l => l.Id).ToList();
        var receipts = await db.Purchases.AsNoTracking().Where(p => p.Lines.Any(l => l.OrderLineId != null && lineIds.Contains(l.OrderLineId.Value)))
            .OrderBy(p => p.Date).ThenBy(p => p.CreatedAt)
            .Select(p => new PurchaseOrderReceipt(p.Id, p.PurchaseNo, p.Kind, p.Status, p.Date)).ToListAsync(ct);
        return new PurchaseOrderDetail(o.Id, o.OrderNo, o.Status, o.Date, o.ExpectedDate, o.VendorPartyId, vendorName, o.BranchId, branchName, o.StoreId,
            storeName, o.Notes, o.Total, Share(o.Lines, received), receipts.Count == 0, o.CreatedAt, lines, receipts);
    }

    public Task<Guid> CreateAsync(SavePurchaseOrderCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var o = new PurchaseOrder { Id = Uuid.New(), CreatedAt = clock.UtcNow, CreatedByUserId = ActorId };
        await FillAsync(o, c, ct);
        var number = await series.NextAsync(DocumentTypes.PurchaseOrder, o.BranchId, o.Date, ct);
        (o.Number, o.OrderNo) = (number.Number, number.Text);
        db.PurchaseOrders.Add(o);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
        {
            throw new ProblemException(409, PurchasingErrors.Invalid, $"Number {o.OrderNo} is already used. Check the series in Settings → Series setup.");
        }
        await AuditAsync(AuditActions.PurchaseOrderSaved, o, ct);
        return o.Id;
    }, ct);

    public Task UpdateAsync(Guid id, SavePurchaseOrderCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var o = await ForChangeAsync(id, ct);
        db.PurchaseOrderLines.RemoveRange(o.Lines);
        await db.SaveChangesAsync(ct);   // old lines out first: the new ones reuse their line numbers
        o.Lines.Clear();
        await FillAsync(o, c, ct);
        db.PurchaseOrderLines.AddRange(o.Lines);
        o.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        await AuditAsync(AuditActions.PurchaseOrderSaved, o, ct);
    }, ct);

    public Task DeleteAsync(Guid id, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var o = await ForChangeAsync(id, ct);
        db.PurchaseOrders.Remove(o);
        await db.SaveChangesAsync(ct);
        await AuditAsync(AuditActions.PurchaseOrderDeleted, o, ct);
    }, ct);

    /// <summary>Closed: no more goods expected; GRNs cannot receive on it. Open again any time.</summary>
    public Task SetClosedAsync(Guid id, bool closed, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var o = await db.PurchaseOrders.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NotFound();
        await branches.EnsureAllowedAsync(o.BranchId, ct);
        o.Status = closed ? PurchaseOrderStatus.Closed : PurchaseOrderStatus.Open;
        o.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        await AuditAsync(AuditActions.PurchaseOrderClosed, o, ct);
    }, ct);

    // ------------------------------------------------------------------ helpers

    private async Task FillAsync(PurchaseOrder o, SavePurchaseOrderCommand c, CancellationToken ct)
    {
        var store = await stores.ForWriteAsync(c.StoreId, ct);
        var vendor = await db.Parties.AsNoTracking().FirstOrDefaultAsync(x => x.Id == c.VendorPartyId, ct) ?? throw Invalid("Choose the vendor from the list.");
        if ((vendor.Roles & PartyRoles.Vendor) == 0) throw Invalid($"{vendor.Name} is not a vendor. Tick Vendor on the party first.");
        if (!vendor.IsActive) throw Invalid($"{vendor.Name} is switched off.");
        if (vendor.BranchId is { } b && b != store.BranchId) throw Invalid($"{vendor.Name} belongs to another branch.");
        if (c.ExpectedDate is { } e && e < c.Date) throw Invalid("The expected date cannot be before the order date.");
        if (c.Lines.Count == 0) throw Invalid("Add at least one product.");
        if (c.Lines.Count > MaxLines) throw Invalid($"An order can have up to {MaxLines} lines.");

        (o.BranchId, o.StoreId, o.VendorPartyId, o.Date, o.ExpectedDate, o.Notes) = (store.BranchId, store.Id, vendor.Id, c.Date, c.ExpectedDate, Clean(c.Notes));
        var cache = new Dictionary<Guid, ProductDetail>();
        var no = 0;
        foreach (var i in c.Lines)
        {
            if (!cache.TryGetValue(i.ProductId, out var p))
                cache[i.ProductId] = p = await products.FindAsync(i.ProductId, visibleOnly: true, ct) ?? throw Invalid("Choose each product from the list.");
            if (!p.IsActive) throw Invalid($"{p.Name} is switched off.");
            if (p.Type == ProductType.Service) throw Invalid($"{p.Name} is a service: it is not received into stock.");
            if (p.BranchIds.Count > 0 && !p.BranchIds.Contains(store.BranchId)) throw Invalid($"{p.Name} is not used by this branch.");
            var unit = p.Units.FirstOrDefault(u => u.Id == i.ProductUnitId && u.IsActive) ?? throw Invalid($"{p.Name}: choose one of its units.");
            if (i.Qty <= 0) throw Invalid($"{p.Name}: the quantity must be above 0.");
            if (i.Rate < 0) throw Invalid($"{p.Name}: the rate cannot be below 0.");
            var variant = ProductService.VariantOf(p, i.VariantId);
            var factor = ProductService.FactorFor(p, unit, variant);
            var baseQty = Math.Round(i.Qty * factor, ProductService.BaseQtyDecimals, MidpointRounding.AwayFromZero);
            if (baseQty == 0) throw Invalid($"{p.Name}: the quantity is too small for its base unit.");
            o.Lines.Add(new PurchaseOrderLine
            {
                Id = Uuid.New(), OrderId = o.Id, LineNo = ++no, ProductId = p.Id, VariantId = variant.Id, ProductUnitId = unit.Id, Qty = i.Qty,
                Factor = factor, BaseQty = baseQty, Rate = i.Rate, Amount = Money(i.Qty * i.Rate), Notes = Clean(i.Notes),
            });
        }
        o.Total = o.Lines.Sum(l => l.Amount);
    }

    private async Task<PurchaseOrder> ForChangeAsync(Guid id, CancellationToken ct)
    {
        await AccountsLock.AcquireAsync(db, TenantId, $"purchase-order:{id:N}", ct);
        var o = await db.PurchaseOrders.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NotFound();
        await branches.EnsureAllowedAsync(o.BranchId, ct);
        var lineIds = o.Lines.Select(l => l.Id).ToList();
        var receipt = await db.Purchases.Where(p => p.Lines.Any(l => l.OrderLineId != null && lineIds.Contains(l.OrderLineId.Value)))
            .Select(p => p.PurchaseNo ?? "a draft GRN").FirstOrDefaultAsync(ct);
        if (receipt is not null)
            throw new ProblemException(409, PurchasingErrors.InUse, $"Goods are received on {o.OrderNo} ({receipt}), so it cannot be changed. Close it instead.");
        return o;
    }

    /// <summary>Base qty received per order line: posted GRNs and direct purchases that name it.</summary>
    private async Task<Dictionary<Guid, decimal>> ReceivedBaseAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken ct) =>
        await (from l in db.PurchaseLines
               join p in db.Purchases on l.PurchaseId equals p.Id
               join ol in db.PurchaseOrderLines on l.OrderLineId equals ol.Id
               where p.Status == PurchaseStatus.Posted && orderIds.Contains(ol.OrderId)
               group l.BaseQty by ol.Id into g
               select new { g.Key, Qty = g.Sum() }).ToDictionaryAsync(x => x.Key, x => x.Qty, ct);

    private async Task<Dictionary<Guid, decimal>> ReceivedShareAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken ct)
    {
        if (orderIds.Count == 0) return [];
        var received = await ReceivedBaseAsync(orderIds, ct);
        var lines = await db.PurchaseOrderLines.AsNoTracking().Where(l => orderIds.Contains(l.OrderId)).ToListAsync(ct);
        return lines.GroupBy(l => l.OrderId).ToDictionary(g => g.Key, g => Share(g, received));
    }

    /// <summary>Received share of the value; a line counts up to what was ordered, and a free order by quantity.</summary>
    internal static decimal Share(IEnumerable<PurchaseOrderLine> lines, IReadOnlyDictionary<Guid, decimal> receivedBase)
    {
        var list = lines.ToList();
        decimal Done(PurchaseOrderLine l) => Math.Min(1, receivedBase.GetValueOrDefault(l.Id) / l.BaseQty);
        var total = list.Sum(l => l.Amount);
        if (total > 0) return Math.Round(list.Sum(l => l.Amount * Done(l)) / total, 4);
        return list.Count == 0 ? 0 : Math.Round(list.Sum(Done) / list.Count, 4);
    }

    private Task AuditAsync(string action, PurchaseOrder o, CancellationToken ct) =>
        audit.WriteAsync(new AuditEntry(action, TenantId, ActorId, "PurchaseOrder", o.Id,
            new { o.OrderNo, o.Status, o.Date, o.VendorPartyId, o.Total, lines = o.Lines.Count }), ct);

    private static decimal Money(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);
    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static ProblemException Invalid(string message) => ProblemException.BadRequest(PurchasingErrors.Invalid, message);
    private static ProblemException NotFound() => ProblemException.NotFound(PurchasingErrors.OrderNotFound, "Purchase order not found.");
}

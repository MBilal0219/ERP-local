using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Production;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Stock;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts;
using EAS.PropertyERP.Modules.Accounts.Fiscal;
using EAS.PropertyERP.Modules.Accounts.Mappings;
using EAS.PropertyERP.Modules.Accounts.Posting;
using EAS.PropertyERP.Modules.Company.Series;
using EAS.PropertyERP.Modules.Products.Boms;
using EAS.PropertyERP.Modules.Products.Items;
using EAS.PropertyERP.Modules.Stock;
using EAS.PropertyERP.Modules.Stock.Ledger;
using EAS.PropertyERP.Modules.Stock.Stores;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Production;

/// <summary>
/// Production orders (ERP module 09), in guided steps:
/// <list type="number">
/// <item>Plan: a product with an active BOM and how many to make. The BOM gives the materials for that quantity.</item>
/// <item>Issue material (once or more): FIFO out of the raw store. Voucher STV: Dr work in progress / Cr each material's stock account.</item>
/// <item>Finish: good pieces into the finished store at actual cost, scrap into the raw store at its cost rate, the contractor's
/// labour. Voucher STV: Dr WIP / Cr contractor (labour); Dr scrap stock and Dr finished stock / Cr WIP. WIP is back to zero:
/// cost per piece = (material issued + labour − scrap) / good pieces.</item>
/// </list>
/// Cancel brings issued material back at its own batch cost and reverses the vouchers; a finished order only while its goods
/// and scrap are untouched. A planned order is edited or deleted; once material moved it is cancelled, never changed.
/// Materials and goods use each product's default variant.
/// </summary>
public sealed class ProductionService(
    AppDbContext db, ITenantContext tenant, IBranchScope branches, StoreService stores, StockLedgerWriter ledger, ProductService products,
    BomService boms, SeriesService series, FiscalService fiscal, IPostingService posting, AccountMappingService mappings, IAuditLogger audit, IClock clock)
{
    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid ActorId => tenant.UserId ?? Guid.Empty;

    // ------------------------------------------------------------------ read

    /// <summary>Products that can be made: active, with an active BOM.</summary>
    public async Task<IReadOnlyList<MakeableProduct>> MakeableAsync(CancellationToken ct = default)
    {
        var rows = await (from b in db.ProductBoms.AsNoTracking()
                          join p in db.Products.AsNoTracking() on b.ProductId equals p.Id
                          join u in db.MeasureUnits.AsNoTracking() on p.BaseUnitId equals u.Id
                          where b.IsActive && p.IsActive
                          orderby p.Name
                          select new { p.Id, p.Sku, p.Name, u.Code, BomId = b.Id, b.Version, b.OutputQty }).ToListAsync(ct);
        var result = new List<MakeableProduct>();
        foreach (var r in rows)
        {
            var bom = await boms.GetAsync(r.Id, r.BomId, ct);
            result.Add(new MakeableProduct(r.Id, r.Sku, r.Name, r.Code, r.BomId, r.Version, r.OutputQty, StandardOf(bom)));
        }
        return result;
    }

    /// <summary>What making <paramref name="qty"/> takes, with what the raw store has now.</summary>
    public async Task<ProductionPlan> PlanAsync(Guid productId, decimal qty, Guid? rawStoreId, CancellationToken ct = default)
    {
        if (qty <= 0) throw Invalid("Enter how many to make (above 0).");
        var (product, bom) = await ProductAndBomAsync(productId, ct);
        var materials = new List<PlanMaterial>();
        foreach (var m in Needs(bom, qty))
        {
            var available = rawStoreId is { } store ? (await ledger.BalancesAsync(store, m.ProductId, null, ct)).Sum(b => b.Qty) : 0;
            materials.Add(m with { Available = available });
        }
        return new ProductionPlan(product.Id, product.Name, product.BaseUnitCode, bom.Id, bom.Version, qty, materials, ScrapOf(bom, qty),
            LabourPerPiece(bom), StandardOf(bom), bom.Cost.Missing);
    }

    public async Task<IReadOnlyList<ProductionListItem>> ListAsync(ProductionStatus? status, CancellationToken ct = default)
    {
        var visible = (await branches.GetAsync(ct)).VisibleIds;
        var query = db.ProductionOrders.AsNoTracking().Where(o => visible.Contains(o.BranchId));
        if (status is { } s) query = query.Where(o => o.Status == s);
        return await (from o in query
                      join p in db.Products on o.ProductId equals p.Id
                      join u in db.MeasureUnits on p.BaseUnitId equals u.Id
                      join raw in db.Stores on o.RawStoreId equals raw.Id
                      join fin in db.Stores on o.FinishedStoreId equals fin.Id
                      orderby o.Date descending, o.Number descending
                      select new ProductionListItem(o.Id, o.OrderNo, o.Date, o.Status, o.ProductId, p.Name, u.Code, o.PlannedQty, o.GoodQty, o.UnitCost,
                          o.StandardUnitCost, raw.Name, fin.Name, o.BranchId))
            .Take(1000).ToListAsync(ct);
    }

    public async Task<ProductionDetail> GetAsync(Guid id, CancellationToken ct = default)
    {
        var o = await db.ProductionOrders.AsNoTracking().Include(x => x.Materials).Include(x => x.Issues).Include(x => x.Scrap)
            .FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NotFound();
        await branches.EnsureAllowedAsync(o.BranchId, ct);
        var (product, bom) = (await products.FindAsync(o.ProductId, visibleOnly: false, ct) ?? throw NotFound(), await boms.GetAsync(o.ProductId, o.BomId, ct));
        var storeNames = await db.Stores.AsNoTracking().Where(s => s.Id == o.RawStoreId || s.Id == o.FinishedStoreId).ToDictionaryAsync(s => s.Id, s => s.Name, ct);
        var contractor = o.ContractorPartyId is { } cid ? await db.Parties.AsNoTracking().Where(p => p.Id == cid).Select(p => p.Name).FirstOrDefaultAsync(ct) : null;

        var needs = Needs(bom, o.PlannedQty).ToDictionary(m => m.ProductId);
        var materials = new List<PlanMaterial>();
        foreach (var m in o.Materials.OrderBy(x => x.LineNo))
        {
            // The BOM version may have been edited since the plan: a material no longer on it still shows by its own name.
            var plan = needs.GetValueOrDefault(m.ProductId) ?? await MaterialOfAsync(m.ProductId, ct);
            var available = o.Status is ProductionStatus.Planned or ProductionStatus.InProgress
                ? (await ledger.BalancesAsync(o.RawStoreId, m.ProductId, null, ct)).Sum(b => b.Qty) : 0;
            materials.Add(plan with { Required = m.PlannedQty, Available = available, Issued = m.IssuedQty, IssuedValue = m.IssuedValue });
        }

        var entryIds = o.Issues.Where(i => i.JournalEntryId is not null).Select(i => i.JournalEntryId!.Value).Append(o.FinishEntryId ?? Guid.Empty).ToList();
        var voucherNos = await db.JournalEntries.AsNoTracking().Where(e => entryIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.VoucherNo, ct);
        var issues = o.Issues.OrderBy(i => i.Date).ThenBy(i => i.CreatedAt)
            .Select(i => new ProductionIssueItem(i.Id, i.Date, i.Value, i.JournalEntryId is { } j ? voucherNos.GetValueOrDefault(j) : null)).ToList();

        var scrapIds = o.Scrap.Select(s => s.ProductId).ToList();
        var scrapNames = await (from p in db.Products.AsNoTracking() join u in db.MeasureUnits on p.BaseUnitId equals u.Id
                                where scrapIds.Contains(p.Id) select new { p.Id, p.Name, u.Code }).ToDictionaryAsync(x => x.Id, ct);
        var scrap = o.Scrap.Select(s => new ProductionScrapItem(s.ProductId, scrapNames[s.ProductId].Name, scrapNames[s.ProductId].Code, s.Qty, s.Rate, s.Value)).ToList();

        var outputVariant = o.OutputBatchId is { } ob
            ? await db.StockBatches.AsNoTracking().Where(b => b.Id == ob).Select(b => b.VariantId).FirstOrDefaultAsync(ct) : Guid.Empty;
        var variantName = product.Variants.FirstOrDefault(v => v.Id == outputVariant && !v.IsDefault)?.Name;

        return new ProductionDetail(o.Id, o.OrderNo, o.Date, o.Status, o.BranchId, o.ProductId, product.Name, product.BaseUnitCode, o.BomId, bom.Version,
            o.PlannedQty, o.RawStoreId, storeNames.GetValueOrDefault(o.RawStoreId, ""), o.FinishedStoreId, storeNames.GetValueOrDefault(o.FinishedStoreId, ""),
            o.ContractorPartyId, contractor, o.Notes, o.StandardUnitCost, LabourPerPiece(bom), materials, ScrapOf(bom, o.PlannedQty), issues,
            o.CompletedDate, o.GoodQty, o.RejectedQty, o.MaterialCost, o.LabourCost, o.ScrapValue, o.TotalCost, o.UnitCost,
            o.FinishEntryId is { } f ? voucherNos.GetValueOrDefault(f) : null, scrap, o.CancelDate, o.CancelReason, o.CreatedAt, variantName);
    }

    // ------------------------------------------------------------------ plan

    public Task<Guid> CreateAsync(SaveProductionOrderCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var o = new ProductionOrder { Id = Uuid.New(), CreatedAt = clock.UtcNow, CreatedByUserId = ActorId };
        await FillAsync(o, c, ct);
        var number = await series.NextAsync(DocumentTypes.Production, o.BranchId, o.Date, ct);
        (o.Number, o.OrderNo) = (number.Number, number.Text);
        db.ProductionOrders.Add(o);
        await db.SaveChangesAsync(ct);
        await AuditAsync(AuditActions.ProductionPlanned, o, ct);
        return o.Id;
    }, ct);

    public Task UpdateAsync(Guid id, SaveProductionOrderCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var o = await ForWriteAsync(id, ct);
        if (o.Status != ProductionStatus.Planned) throw Invalid("Material has been issued, so the order cannot be changed. Cancel it and plan it again.");
        db.ProductionMaterials.RemoveRange(o.Materials);
        await db.SaveChangesAsync(ct);   // old lines out first: the new ones reuse their line numbers
        o.Materials.Clear();
        await FillAsync(o, c, ct);
        db.ProductionMaterials.AddRange(o.Materials);
        o.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        await AuditAsync(AuditActions.ProductionPlanned, o, ct);
    }, ct);

    public Task DeleteAsync(Guid id, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var o = await ForWriteAsync(id, ct);
        if (o.Status != ProductionStatus.Planned) throw Invalid("Material has been issued, so the order cannot be deleted. Cancel it instead.");
        db.ProductionOrders.Remove(o);
        await db.SaveChangesAsync(ct);
        await AuditAsync(AuditActions.ProductionDeleted, o, ct);
    }, ct);

    // ------------------------------------------------------------------ issue

    public Task IssueAsync(Guid id, IssueMaterialCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var o = await ForWriteAsync(id, ct);
        if (o.Status is not (ProductionStatus.Planned or ProductionStatus.InProgress)) throw Invalid("Material can only be issued to an open order.");
        if (c.Date < o.Date) throw Invalid("The issue date cannot be before the order date.");
        await fiscal.EnsureOpenAsync(c.Date, ct);
        await stores.ForWriteAsync(o.RawStoreId, ct);
        var lines = (c.Lines ?? []).Where(l => l.Qty != 0).ToList();
        if (lines.Count == 0) throw Invalid("Enter how much of at least one material to issue.");
        if (lines.GroupBy(l => l.ProductId).Any(g => g.Count() > 1)) throw Invalid("Each material once per issue.");

        var issue = new ProductionIssue { Id = Uuid.New(), OrderId = o.Id, Date = c.Date, CreatedAt = clock.UtcNow, CreatedByUserId = ActorId };
        var values = new List<(ProductType Type, decimal Value)>();
        await ledger.LockProductsAsync(lines.Select(l => l.ProductId), ct);
        foreach (var l in lines)
        {
            var m = o.Materials.FirstOrDefault(x => x.ProductId == l.ProductId) ?? throw Invalid("Issue only the order's own materials.");
            var p = await products.FindAsync(m.ProductId, visibleOnly: false, ct) ?? throw Invalid("A material no longer exists.");
            if (l.Qty < 0) throw Invalid($"{p.Name}: the quantity must be above 0.");
            var qty = Math.Round(l.Qty, ProductService.BaseQtyDecimals, MidpointRounding.AwayFromZero);
            // shortcut: material is issued from its default variant only; a material with colours or sizes needs a variant pick here.
            var parts = await ledger.IssueAsync(new StockIssue(o.RawStoreId, m.ProductId, qty, c.Date, StockDocTypes.ProductionIssue, o.Id, m.Id, o.OrderNo), ct);
            var value = parts.Sum(x => x.Value);
            (m.IssuedQty, m.IssuedValue) = (m.IssuedQty + qty, m.IssuedValue + value);
            values.Add((p.Type, value));
        }
        issue.Value = values.Sum(v => v.Value);

        if (issue.Value > 0)
        {
            var wip = await mappings.ResolveAsync(AccountMappingKeys.InventoryWip, ct);
            var post = new List<PostLine> { PostLine.Dr(wip.Id, issue.Value, $"Material into {o.OrderNo}") };
            foreach (var g in await ByAccountAsync(values, ct)) post.Add(PostLine.Cr(g.AccountId, g.Value, $"Material into {o.OrderNo}"));
            issue.JournalEntryId = await posting.PostAsync(new PostVoucherCommand(VoucherTypes.Stock, o.BranchId, c.Date,
                $"Material issued to production {o.OrderNo}", post, Reference: o.OrderNo, SourceType: VoucherSources.Production, SourceId: o.Id), ct);
        }

        o.Issues.Add(issue);
        db.ProductionIssues.Add(issue);
        (o.Status, o.UpdatedAt) = (ProductionStatus.InProgress, clock.UtcNow);
        await db.SaveChangesAsync(ct);
        await AuditAsync(AuditActions.ProductionIssued, o, ct);
    }, ct);

    // ------------------------------------------------------------------ finish

    public Task FinishAsync(Guid id, FinishProductionCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var o = await ForWriteAsync(id, ct);
        if (o.Status != ProductionStatus.InProgress) throw Invalid("Issue material first; only an order in progress can be finished.");
        if (c.Date < o.Issues.Max(i => i.Date)) throw Invalid("The finish date cannot be before the last material issue.");
        if (c.GoodQty <= 0) throw Invalid("Enter how many good pieces were made (above 0).");
        if (c.RejectedQty < 0 || c.LabourCost < 0) throw Invalid("Rejected pieces and labour cannot be below 0.");
        await fiscal.EnsureOpenAsync(c.Date, ct);
        await stores.ForWriteAsync(o.FinishedStoreId, ct);
        var product = await products.FindAsync(o.ProductId, visibleOnly: false, ct) ?? throw NotFound();

        var labour = Money(c.LabourCost);
        Party? contractor = null;
        if (labour > 0)
        {
            if (o.ContractorPartyId is not { } cid) throw Invalid("Choose the contractor on the order to charge labour, or enter 0.");
            contractor = await ContractorAsync(cid, o.BranchId, ct);
        }

        var scrapLines = new List<(ProductionScrap Row, ProductType Type)>();
        foreach (var s in (c.Scrap ?? []).Where(s => s.Qty != 0))
        {
            var sp = await products.FindAsync(s.ProductId, visibleOnly: false, ct) ?? throw Invalid("Choose each scrap from the products.");
            if (sp.Type != ProductType.Scrap) throw Invalid($"{sp.Name} is not a scrap product.");
            if (s.Qty < 0) throw Invalid($"{sp.Name}: the quantity must be above 0.");
            if (scrapLines.Any(x => x.Row.ProductId == sp.Id)) throw Invalid($"{sp.Name} is entered twice.");
            var qty = Math.Round(s.Qty, ProductService.BaseQtyDecimals, MidpointRounding.AwayFromZero);
            var rate = sp.CostRate ?? 0;
            scrapLines.Add((new ProductionScrap { Id = Uuid.New(), OrderId = o.Id, ProductId = sp.Id, Qty = qty, Rate = rate, Value = Money(qty * rate) }, sp.Type));
        }

        var variant = ProductService.VariantOf(product, c.VariantId);   // a product with colours or sizes says which one was made
        var goodQty = Math.Round(c.GoodQty, ProductService.BaseQtyDecimals, MidpointRounding.AwayFromZero);
        o.MaterialCost = o.Materials.Sum(m => m.IssuedValue);
        o.LabourCost = labour;
        o.ScrapValue = scrapLines.Sum(s => s.Row.Value);
        o.TotalCost = o.MaterialCost + o.LabourCost - o.ScrapValue;
        if (o.TotalCost < 0) throw Invalid("The scrap is worth more than the material and labour. Check the scrap quantities.");
        (o.GoodQty, o.RejectedQty, o.CompletedDate) = (goodQty, Math.Round(c.RejectedQty, 3), c.Date);
        o.UnitCost = Math.Round(o.TotalCost / goodQty, 4, MidpointRounding.AwayFromZero);

        await ledger.LockProductsAsync(scrapLines.Select(s => s.Row.ProductId).Append(o.ProductId), ct);
        var output = await ledger.ReceiveAsync(new StockReceipt(o.FinishedStoreId, o.ProductId, goodQty, o.UnitCost, c.Date, StockDocTypes.ProductionOutput,
            o.Id, null, o.OrderNo, o.OrderNo, Value: o.TotalCost, VariantId: variant.Id), ct);
        o.OutputBatchId = output.BatchId;
        foreach (var (row, _) in scrapLines)
        {
            var part = await ledger.ReceiveAsync(new StockReceipt(o.RawStoreId, row.ProductId, row.Qty, row.Rate, c.Date, StockDocTypes.ScrapRecovery,
                o.Id, row.Id, o.OrderNo, $"{o.OrderNo}/S{o.Scrap.Count + 1}", Value: row.Value), ct);
            row.BatchId = part.BatchId;
            o.Scrap.Add(row);
            db.ProductionScrap.Add(row);
        }

        var wip = await mappings.ResolveAsync(AccountMappingKeys.InventoryWip, ct);
        var post = new List<PostLine>();
        if (labour > 0)
        {
            post.Add(PostLine.Dr(wip.Id, labour, $"Labour on {o.OrderNo}"));
            post.Add(PostLine.Cr(contractor!.LedgerAccountId, labour, $"Labour on {o.OrderNo}"));
        }
        foreach (var g in await ByAccountAsync(scrapLines.Select(s => (s.Type, s.Row.Value)), ct)) post.Add(PostLine.Dr(g.AccountId, g.Value, "Scrap recovered"));
        if (o.ScrapValue > 0) post.Add(PostLine.Cr(wip.Id, o.ScrapValue, "Scrap recovered"));
        if (o.TotalCost > 0)
        {
            var finished = await mappings.ResolveAsync(StockAccounts.KeyFor(product.Type), ct);
            post.Add(PostLine.Dr(finished.Id, o.TotalCost, $"{goodQty:0.###} {product.BaseUnitCode} {product.Name} made"));
            post.Add(PostLine.Cr(wip.Id, o.TotalCost, $"{goodQty:0.###} {product.BaseUnitCode} {product.Name} made"));
        }
        if (post.Count > 0)
            o.FinishEntryId = await posting.PostAsync(new PostVoucherCommand(VoucherTypes.Stock, o.BranchId, c.Date,
                $"Production {o.OrderNo} finished: {goodQty:0.###} {product.BaseUnitCode} {product.Name}", post,
                Reference: o.OrderNo, SourceType: VoucherSources.Production, SourceId: o.Id), ct);

        (o.Status, o.UpdatedAt) = (ProductionStatus.Completed, clock.UtcNow);
        await db.SaveChangesAsync(ct);
        await AuditAsync(AuditActions.ProductionCompleted, o, ct);
    }, ct);

    // ------------------------------------------------------------------ cancel

    public Task CancelAsync(Guid id, DateOnly date, string reason, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        if (string.IsNullOrWhiteSpace(reason)) throw Invalid("Say why it is cancelled.");
        var o = await ForWriteAsync(id, ct);
        if (o.Status == ProductionStatus.Cancelled) throw Invalid("This order is already cancelled.");
        if (date < o.Date) throw Invalid("The cancel date cannot be before the order date.");
        var why = $"Production {o.OrderNo} cancelled: {reason.Trim()}";

        if (o.Status != ProductionStatus.Planned)
        {
            await fiscal.EnsureOpenAsync(date, ct);
            var productIds = o.Materials.Select(m => m.ProductId).Concat(o.Scrap.Select(s => s.ProductId)).Append(o.ProductId);
            await ledger.LockProductsAsync(productIds, ct);

            if (o.Status == ProductionStatus.Completed)
            {
                var made = o.Scrap.Where(s => s.BatchId is not null).Select(s => s.BatchId!.Value).Append(o.OutputBatchId ?? Guid.Empty).ToList();
                var moved = await db.StockLedger.AsNoTracking().AnyAsync(l => made.Contains(l.BatchId) && l.DocId != o.Id, ct);
                if (moved)
                    throw new ProblemException(409, ProductionErrors.InUse,
                        "Some of the goods or scrap this order made have already been sold or moved, so it cannot be cancelled.");
                if (o.OutputBatchId is { } ob)
                    await ledger.IssueAsync(new StockIssue(o.FinishedStoreId, o.ProductId, o.GoodQty, date, StockDocTypes.ProductionCancel, o.Id, null, o.OrderNo, ob), ct);
                foreach (var s in o.Scrap)
                    await ledger.IssueAsync(new StockIssue(o.RawStoreId, s.ProductId, s.Qty, date, StockDocTypes.ProductionCancel, o.Id, s.Id, o.OrderNo, s.BatchId), ct);
                if (o.FinishEntryId is { } fe) await posting.ReverseAsync(fe, date, why, ct);
            }

            // Issued material comes back into the raw store in the same batches, at the same cost.
            var issued = await db.StockLedger.AsNoTracking()
                .Where(l => l.DocId == o.Id && l.DocType == StockDocTypes.ProductionIssue)
                .Select(l => new { l.ProductId, l.DocLineId, l.BatchId, l.QtyOut, l.UnitCost, l.ValueOut }).ToListAsync(ct);
            var batchInfo = await db.StockBatches.AsNoTracking().Where(b => issued.Select(i => i.BatchId).Contains(b.Id))
                .ToDictionaryAsync(b => b.Id, b => (b.BatchNo, b.ReceivedDate), ct);
            foreach (var g in issued.GroupBy(i => (i.ProductId, i.DocLineId)))
            {
                var parts = g.Select(i => new StockPart(i.BatchId, batchInfo[i.BatchId].BatchNo, batchInfo[i.BatchId].ReceivedDate, i.QtyOut, i.UnitCost, i.ValueOut)).ToList();
                await ledger.MoveInAsync(o.RawStoreId, g.Key.ProductId, parts, date, StockDocTypes.ProductionCancel, o.Id, g.Key.DocLineId, o.OrderNo, ct);
            }
            foreach (var i in o.Issues.Where(i => i.JournalEntryId is not null)) await posting.ReverseAsync(i.JournalEntryId!.Value, date, why, ct);
        }

        o.Status = ProductionStatus.Cancelled;
        (o.CancelDate, o.CancelReason, o.UpdatedAt) = (date, reason.Trim(), clock.UtcNow);
        await db.SaveChangesAsync(ct);
        await AuditAsync(AuditActions.ProductionCancelled, o, ct);
    }, ct);

    // ------------------------------------------------------------------ helpers

    private async Task FillAsync(ProductionOrder o, SaveProductionOrderCommand c, CancellationToken ct)
    {
        if (c.PlannedQty <= 0) throw Invalid("Enter how many to make (above 0).");
        var raw = await stores.ForWriteAsync(c.RawStoreId, ct);
        var finished = await stores.ForWriteAsync(c.FinishedStoreId, ct);
        if (raw.BranchId != finished.BranchId) throw Invalid("Both stores must be in the same branch.");
        var (product, bom) = await ProductAndBomAsync(c.ProductId, ct);
        if (product.BranchIds.Count > 0 && !product.BranchIds.Contains(raw.BranchId)) throw Invalid($"{product.Name} is not used by this branch.");
        if (c.ContractorPartyId is { } cid) await ContractorAsync(cid, raw.BranchId, ct);

        (o.BranchId, o.Date, o.ProductId, o.BomId) = (raw.BranchId, c.Date, product.Id, bom.Id);
        (o.PlannedQty, o.RawStoreId, o.FinishedStoreId, o.ContractorPartyId) = (Math.Round(c.PlannedQty, 3), raw.Id, finished.Id, c.ContractorPartyId);
        (o.Notes, o.StandardUnitCost) = (Clean(c.Notes), StandardOf(bom));
        var no = 0;
        foreach (var m in Needs(bom, o.PlannedQty))
            o.Materials.Add(new ProductionMaterial { Id = Uuid.New(), OrderId = o.Id, LineNo = ++no, ProductId = m.ProductId, PlannedQty = m.Required });
    }

    private async Task<(ProductDetail Product, BomDetail Bom)> ProductAndBomAsync(Guid productId, CancellationToken ct)
    {
        var product = await products.FindAsync(productId, visibleOnly: true, ct) ?? throw Invalid("Choose the product to make.");
        if (!product.IsActive) throw Invalid($"{product.Name} is switched off.");
        var bomId = await db.ProductBoms.AsNoTracking().Where(b => b.ProductId == productId && b.IsActive).Select(b => (Guid?)b.Id).FirstOrDefaultAsync(ct)
                    ?? throw Invalid($"{product.Name} has no active BOM. Add one on the product first (Products → {product.Name} → BOM).");
        return (product, await boms.GetAsync(productId, bomId, ct));
    }

    /// <summary>The BOM's materials for <paramref name="qty"/> pieces, the same material on two lines added up.</summary>
    private static IEnumerable<PlanMaterial> Needs(BomDetail bom, decimal qty) =>
        bom.Lines.GroupBy(l => l.ComponentId).Select(g =>
        {
            var first = g.First();
            var required = Math.Round(g.Sum(l => l.BaseQty) * qty / bom.OutputQty, 3, MidpointRounding.AwayFromZero);
            var cost = Money(g.Sum(l => l.Amount) * qty / bom.OutputQty);
            return new PlanMaterial(first.ComponentId, first.ComponentSku, first.ComponentName, first.BaseUnitCode, required, 0, 0, 0, cost);
        });

    private async Task<PlanMaterial> MaterialOfAsync(Guid productId, CancellationToken ct)
    {
        var p = await products.FindAsync(productId, visibleOnly: false, ct) ?? throw NotFound();
        return new PlanMaterial(p.Id, p.Sku, p.Name, p.BaseUnitCode, 0, 0, 0, 0, 0);
    }

    private static IReadOnlyList<PlanScrap> ScrapOf(BomDetail bom, decimal qty) =>
        bom.Lines.Where(l => l.ScrapProductId is not null && l.ScrapQty is > 0)
            .GroupBy(l => l.ScrapProductId!.Value)
            .Select(g => new PlanScrap(g.Key, g.First().ScrapName!, g.First().ScrapUnitCode!,
                Math.Round(g.Sum(l => l.ScrapQty!.Value) * qty / bom.OutputQty, 3, MidpointRounding.AwayFromZero), g.First().ScrapRate ?? 0))
            .ToList();

    /// <summary>The BOM's cost per piece without overhead: production does not book overhead yet, so planned and actual compare like for like.</summary>
    private static decimal StandardOf(BomDetail bom) =>
        Math.Round((bom.Cost.Total - bom.Cost.Overhead) / bom.OutputQty, 4, MidpointRounding.AwayFromZero);

    private static decimal LabourPerPiece(BomDetail bom) => Math.Round(bom.Cost.Labour / bom.OutputQty, 4, MidpointRounding.AwayFromZero);

    private async Task<ProductionOrder> ForWriteAsync(Guid id, CancellationToken ct)
    {
        await AccountsLock.AcquireAsync(db, TenantId, $"production:{id:N}", ct);   // two clicks must not issue or finish twice
        var o = await db.ProductionOrders.Include(x => x.Materials).Include(x => x.Issues).Include(x => x.Scrap)
            .FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NotFound();
        await branches.EnsureAllowedAsync(o.BranchId, ct);
        return o;
    }

    private async Task<Party> ContractorAsync(Guid partyId, Guid branchId, CancellationToken ct)
    {
        var p = await db.Parties.AsNoTracking().FirstOrDefaultAsync(x => x.Id == partyId, ct) ?? throw Invalid("Choose the contractor from the list.");
        if ((p.Roles & PartyRoles.Contractor) == 0) throw Invalid($"{p.Name} is not a contractor. Tick Contractor on the party first.");
        if (!p.IsActive) throw Invalid($"{p.Name} is switched off.");
        if (p.BranchId is { } b && b != branchId) throw Invalid($"{p.Name} belongs to another branch.");
        return p;
    }

    private async Task<IReadOnlyList<(Guid AccountId, decimal Value)>> ByAccountAsync(IEnumerable<(ProductType Type, decimal Value)> values, CancellationToken ct)
    {
        var result = new Dictionary<Guid, decimal>();
        foreach (var g in values.GroupBy(v => StockAccounts.KeyFor(v.Type)))
        {
            var sum = g.Sum(v => v.Value);
            if (sum <= 0) continue;
            var account = await mappings.ResolveAsync(g.Key, ct);
            result[account.Id] = result.GetValueOrDefault(account.Id) + sum;
        }
        return result.Select(kv => (kv.Key, kv.Value)).ToList();
    }

    private Task AuditAsync(string action, ProductionOrder o, CancellationToken ct) =>
        audit.WriteAsync(new AuditEntry(action, TenantId, ActorId, "ProductionOrder", o.Id,
            new { o.Status, o.OrderNo, o.Date, o.ProductId, o.PlannedQty, o.GoodQty, o.TotalCost, o.UnitCost, issues = o.Issues.Count, o.CancelReason }), ct);

    private static decimal Money(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);
    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static ProblemException Invalid(string message) => ProblemException.BadRequest(ProductionErrors.Invalid, message);
    private static ProblemException NotFound() => ProblemException.NotFound(ProductionErrors.NotFound, "Production order not found.");
}

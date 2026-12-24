using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts;
using EAS.PropertyERP.Modules.Products.Items;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Products.Boms;

/// <summary>
/// Versioned bills of materials of made products (ERP module 06 step 3; eas-accounts PRD_BomMain / PRD_BomAdditionalRate).
/// <list type="bullet">
/// <item>Only semi-finished and finished products have one. A version says what <c>OutputQty</c> of the product takes.</item>
/// <item>Each product has one active version; the first is active, a later one when activated. Production (module 09) uses it.</item>
/// <item>A material is a quantity in one of its own units; it costs its own active BOM's cost per unit, else its cost rate.</item>
/// <item>Standard cost = material + labour + overhead − the scrap's value (at the scrap product's rate); per unit = ÷ output.</item>
/// <item>BOMs cannot go round in a loop (a body made from the mora it is a part of).</item>
/// </list>
/// </summary>
public sealed class BomService(AppDbContext db, ITenantContext tenant, ProductService products, IAuditLogger audit, IClock clock)
{
    /// <summary>How deep BOMs may nest (mora › body › blank …).</summary>
    public const int MaxDepth = 12;

    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid ActorId => tenant.UserId ?? Guid.Empty;

    // ------------------------------------------------------------------ read

    public async Task<IReadOnlyList<BomListItem>> ListAsync(Guid productId, CancellationToken ct = default)
    {
        var owner = await products.GetAsync(productId, ct);
        var boms = await db.ProductBoms.AsNoTracking().Where(b => b.ProductId == productId).OrderByDescending(b => b.Version).ToListAsync(ct);
        var ctx = new CostContext(strict: false);
        var list = new List<BomListItem>();
        foreach (var b in boms)
        {
            var e = await EvaluateAsync(owner, await CommandOfAsync(b, ct), ctx, strict: false, ct);
            list.Add(new BomListItem(b.Id, b.Version, b.OutputQty, owner.BaseUnitCode, b.IsActive, e.Lines.Count, e.Cost.CostPerUnit, e.Cost.Missing.Count,
                b.CreatedAt, b.UpdatedAt));
        }
        return list;
    }

    public async Task<BomDetail> GetAsync(Guid productId, Guid bomId, CancellationToken ct = default)
    {
        var owner = await products.GetAsync(productId, ct);
        var bom = await db.ProductBoms.AsNoTracking().FirstOrDefaultAsync(b => b.Id == bomId && b.ProductId == productId, ct) ?? throw NotFound();
        var e = await EvaluateAsync(owner, await CommandOfAsync(bom, ct), new CostContext(strict: false), strict: false, ct);
        return new BomDetail(bom.Id, productId, bom.Version, bom.OutputQty, owner.BaseUnitCode, bom.IsActive, bom.Notes, bom.CreatedAt, bom.UpdatedAt,
            e.Lines, e.Labour, e.Overheads, e.Cost);
    }

    /// <summary>The cost of a BOM being edited, checked as a save would check it but not saved: the editor's live "cost per piece".</summary>
    public async Task<BomDetail> PreviewAsync(Guid productId, SaveBomCommand c, CancellationToken ct = default)
    {
        var owner = await MadeAsync(productId, ct);
        var e = await EvaluateAsync(owner, c, new CostContext(strict: true), strict: true, ct);
        return new BomDetail(Guid.Empty, productId, 0, c.OutputQty, owner.BaseUnitCode, false, Clean(c.Notes), null, null, e.Lines, e.Labour, e.Overheads, e.Cost);
    }

    // ------------------------------------------------------------------ write

    /// <summary>A new version (the next number). The product's first version is active; a later one only when <paramref name="activate"/>.</summary>
    public Task<Guid> CreateAsync(Guid productId, SaveBomCommand c, bool activate, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var owner = await MadeAsync(productId, ct);
        var e = await EvaluateAsync(owner, c, new CostContext(strict: true), strict: true, ct);
        var versions = await db.ProductBoms.Where(b => b.ProductId == productId).Select(b => b.Version).ToListAsync(ct);
        if (activate && versions.Count > 0)
            await db.ProductBoms.Where(b => b.ProductId == productId && b.IsActive).ExecuteUpdateAsync(s => s.SetProperty(b => b.IsActive, false), ct);
        var bom = new ProductBom
        {
            Id = Uuid.New(), ProductId = productId, Version = versions.Count == 0 ? 1 : versions.Max() + 1, IsActive = activate || versions.Count == 0,
            OutputQty = c.OutputQty, Notes = Clean(c.Notes), CreatedAt = clock.UtcNow, CreatedByUserId = ActorId,
        };
        db.ProductBoms.Add(bom);
        await db.SaveChangesAsync(ct);
        await SaveRowsAsync(bom, c, ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.ProductBomCreated, TenantId, ActorId, "ProductBom", bom.Id, Snapshot(owner, bom, e)), ct);
        return bom.Id;
    }, ct);

    public Task UpdateAsync(Guid productId, Guid bomId, SaveBomCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var owner = await MadeAsync(productId, ct);
        var bom = await db.ProductBoms.FirstOrDefaultAsync(b => b.Id == bomId && b.ProductId == productId, ct) ?? throw NotFound();
        var before = await GetAsync(productId, bomId, ct);
        var e = await EvaluateAsync(owner, c, new CostContext(strict: true), strict: true, ct);
        (bom.OutputQty, bom.Notes, bom.UpdatedAt) = (c.OutputQty, Clean(c.Notes), clock.UtcNow);
        await db.SaveChangesAsync(ct);
        await SaveRowsAsync(bom, c, ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.ProductBomUpdated, TenantId, ActorId, "ProductBom", bom.Id, new
        {
            before = new { before.OutputQty, Lines = before.Lines.Count, before.Cost.CostPerUnit },
            after = Snapshot(owner, bom, e),
        }), ct);
    }, ct);

    /// <summary>Makes a version the one in use; the version before it stays as history.</summary>
    public Task ActivateAsync(Guid productId, Guid bomId, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var owner = await MadeAsync(productId, ct);
        var bom = await db.ProductBoms.FirstOrDefaultAsync(b => b.Id == bomId && b.ProductId == productId, ct) ?? throw NotFound();
        if (bom.IsActive) return;
        // Checked again: since it was saved, another BOM may have come to use this product (a loop once it is active).
        var e = await EvaluateAsync(owner, await CommandOfAsync(bom, ct), new CostContext(strict: true), strict: true, ct);
        await db.ProductBoms.Where(b => b.ProductId == productId && b.IsActive).ExecuteUpdateAsync(s => s.SetProperty(b => b.IsActive, false), ct);
        (bom.IsActive, bom.UpdatedAt) = (true, clock.UtcNow);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.ProductBomActivated, TenantId, ActorId, "ProductBom", bom.Id, Snapshot(owner, bom, e)), ct);
    }, ct);

    /// <summary>The active version goes only when it is the last one. Production orders (module 09) will add their own guard.</summary>
    public Task DeleteAsync(Guid productId, Guid bomId, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var owner = await products.GetAsync(productId, ct);
        var bom = await db.ProductBoms.FirstOrDefaultAsync(b => b.Id == bomId && b.ProductId == productId, ct) ?? throw NotFound();
        if (bom.IsActive && await db.ProductBoms.AnyAsync(b => b.ProductId == productId && b.Id != bomId, ct))
            throw new ProblemException(409, ProductErrors.BomActive, "This is the version in use. Make another version active first.");
        db.ProductBoms.Remove(bom);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.ProductBomDeleted, TenantId, ActorId, "ProductBom", bomId,
            new { owner.Sku, owner.Name, bom.Version, bom.IsActive }), ct);
    }, ct);

    private async Task SaveRowsAsync(ProductBom bom, SaveBomCommand c, CancellationToken ct)
    {
        await db.ProductBomLines.Where(l => l.BomId == bom.Id).ExecuteDeleteAsync(ct);
        await db.ProductBomLabour.Where(l => l.BomId == bom.Id).ExecuteDeleteAsync(ct);
        await db.ProductBomOverheads.Where(o => o.BomId == bom.Id).ExecuteDeleteAsync(ct);
        db.ProductBomLines.AddRange((c.Lines ?? []).Select((l, i) => new ProductBomLine
        {
            Id = Uuid.New(), BomId = bom.Id, ComponentId = l.ComponentId, ProductUnitId = l.ProductUnitId, Qty = l.Qty,
            ScrapProductId = l.ScrapProductId, ScrapQty = l.ScrapProductId is null ? null : l.ScrapQty, SortOrder = i,
        }));
        db.ProductBomLabour.AddRange((c.Labour ?? []).Select((l, i) => new ProductBomLabour
        {
            Id = Uuid.New(), BomId = bom.Id, Operation = l.Operation.Trim(), RateType = l.RateType, Rate = l.Rate,
            Hours = l.RateType == LabourRateType.PerHour ? l.Hours : null, SortOrder = i,
        }));
        db.ProductBomOverheads.AddRange((c.Overheads ?? []).Select((o, i) => new ProductBomOverhead
        {
            Id = Uuid.New(), BomId = bom.Id, Name = o.Name.Trim(), Basis = o.Basis, Value = o.Value, SortOrder = i,
        }));
        await db.SaveChangesAsync(ct);
    }

    // ------------------------------------------------------------------ costing

    private sealed record Evaluated(
        IReadOnlyList<BomLineItem> Lines, IReadOnlyList<BomLabourItem> Labour, IReadOnlyList<BomOverheadItem> Overheads, BomCost Cost);

    private sealed record UnitCost(decimal? Cost, string Source, bool Incomplete);

    /// <summary>
    /// One costing pass. <see cref="Making"/>: the products whose BOM is being costed, outermost first; meeting one of them again is a loop.
    /// Strict: a loop is refused (saving); otherwise the looping material costs nothing (reading).
    /// </summary>
    private sealed class CostContext(bool strict)
    {
        public bool Strict { get; } = strict;
        public List<ProductDetail> Making { get; } = [];
        public Dictionary<(Guid, bool), ProductDetail?> Products { get; } = [];
        public Dictionary<Guid, UnitCost> UnitCosts { get; } = [];
    }

    /// <param name="strict">Check the rows as a save does (materials the caller can see, active units, at least one material).</param>
    private async Task<Evaluated> EvaluateAsync(ProductDetail owner, SaveBomCommand c, CostContext ctx, bool strict, CancellationToken ct)
    {
        if (c.OutputQty <= 0) throw Invalid("Enter how many the BOM makes (above 0).");
        var lines = c.Lines ?? [];
        if (strict && lines.Count == 0) throw Invalid("Add at least one material.");

        ctx.Making.Add(owner);
        try
        {
            var missing = new List<string>();
            void Missing(string text) { if (!missing.Contains(text)) missing.Add(text); }

            var lineItems = new List<BomLineItem>();
            foreach (var l in lines)
            {
                if (l.ComponentId == owner.Id) throw Invalid("A product cannot be a material of its own BOM.");
                var comp = await ProductAsync(l.ComponentId, strict, ctx, ct) ?? throw Invalid("Choose each material from the products.");
                if (strict && comp.Type == ProductType.Service) throw Invalid($"{comp.Name} is a service: it cannot be a material (it has no stock).");
                var unit = comp.Units.FirstOrDefault(u => u.Id == l.ProductUnitId && (u.IsActive || !strict))
                           ?? throw Invalid($"{comp.Name}: choose one of its units.");
                if (l.Qty <= 0) throw Invalid($"{comp.Name}: the quantity must be above 0.");
                var baseQty = Math.Round(l.Qty * unit.FactorToBase, 4, MidpointRounding.AwayFromZero);
                var cost = await UnitCostAsync(comp, ctx, ct);
                if (cost.Cost is null) Missing($"{comp.Name} has no cost rate");
                if (cost.Incomplete) Missing($"{comp.Name}: its BOM has costs missing");

                ProductDetail? scrap = null;
                decimal scrapValue = 0;
                if (l.ScrapProductId is { } sid)
                {
                    scrap = await ProductAsync(sid, strict, ctx, ct) ?? throw Invalid("Choose the scrap from the products.");
                    if (scrap.Type != ProductType.Scrap) throw Invalid($"{scrap.Name} is not a scrap product.");
                    if (l.ScrapQty is not > 0) throw Invalid($"{comp.Name}: enter how much {scrap.Name} it leaves.");
                    if (scrap.CostRate is null) Missing($"{scrap.Name} has no cost rate");
                    scrapValue = Money(l.ScrapQty.Value * (scrap.CostRate ?? 0));
                }
                else if (l.ScrapQty is not null) throw Invalid($"{comp.Name}: choose the scrap product for the scrap quantity.");

                lineItems.Add(new BomLineItem(comp.Id, comp.Sku, comp.Name, unit.Id, unit.Code, l.Qty, unit.FactorToBase, baseQty, comp.BaseUnitCode,
                    cost.Cost, cost.Source, Money(baseQty * (cost.Cost ?? 0)), scrap?.Id, scrap?.Name, scrap?.BaseUnitCode, scrap is null ? null : l.ScrapQty,
                    scrap?.CostRate, scrapValue));
            }

            var labour = new List<BomLabourItem>();
            foreach (var x in c.Labour ?? [])
            {
                var op = x.Operation?.Trim() ?? "";
                if (op.Length == 0) throw Invalid("Name every labour operation (cutting, turning…).");
                if (!Enum.IsDefined(x.RateType)) throw Invalid($"{op}: choose per piece or per hour.");
                if (x.Rate < 0) throw Invalid($"{op}: the rate cannot be below 0.");
                if (x.RateType == LabourRateType.PerHour && x.Hours is not > 0) throw Invalid($"{op}: enter the hours it takes.");
                labour.Add(x.RateType == LabourRateType.PerHour
                    ? new BomLabourItem(op, x.RateType, x.Rate, x.Hours, Money(x.Rate * x.Hours!.Value))
                    : new BomLabourItem(op, x.RateType, x.Rate, null, Money(x.Rate * c.OutputQty)));
            }

            var material = lineItems.Sum(l => l.Amount);
            var overheads = new List<BomOverheadItem>();
            foreach (var x in c.Overheads ?? [])
            {
                var name = x.Name?.Trim() ?? "";
                if (name.Length == 0) throw Invalid("Name every overhead (electricity, machine wear…).");
                if (!Enum.IsDefined(x.Basis)) throw Invalid($"{name}: choose per piece or % of material.");
                if (x.Value < 0) throw Invalid($"{name}: the value cannot be below 0.");
                if (x.Basis == OverheadBasis.PercentOfMaterial && x.Value > 1000) throw Invalid($"{name}: at most 1000% of material.");
                overheads.Add(new BomOverheadItem(name, x.Basis, x.Value,
                    Money(x.Basis == OverheadBasis.PerPiece ? x.Value * c.OutputQty : material * x.Value / 100m)));
            }

            var (lab, ovh, scr) = (labour.Sum(l => l.Amount), overheads.Sum(o => o.Amount), lineItems.Sum(l => l.ScrapValue));
            var total = material + lab + ovh - scr;
            var perUnit = Math.Round(total / c.OutputQty, 4, MidpointRounding.AwayFromZero);
            return new Evaluated(lineItems, labour, overheads, new BomCost(material, lab, ovh, scr, total, c.OutputQty, perUnit, missing));
        }
        finally
        {
            ctx.Making.RemoveAt(ctx.Making.Count - 1);
        }
    }

    /// <summary>A material's cost per base unit: its active BOM's cost per unit (made products), else its cost rate, else none.</summary>
    private async Task<UnitCost> UnitCostAsync(ProductDetail comp, CostContext ctx, CancellationToken ct)
    {
        var loopAt = ctx.Making.FindIndex(p => p.Id == comp.Id);
        if (loopAt >= 0)
        {
            if (ctx.Strict)
                throw Invalid("These BOMs would go round in a loop: " + string.Join(" › ", ctx.Making.Skip(loopAt).Select(p => p.Name).Append(comp.Name)) + ".");
            return new UnitCost(null, "none", false);
        }
        if (ctx.UnitCosts.TryGetValue(comp.Id, out var hit)) return hit;

        UnitCost result;
        var active = ProductService.IsMade(comp.Type)
            ? await db.ProductBoms.AsNoTracking().FirstOrDefaultAsync(b => b.ProductId == comp.Id && b.IsActive, ct)
            : null;
        if (active is not null)
        {
            if (ctx.Making.Count >= MaxDepth)
            {
                if (ctx.Strict) throw Invalid($"BOMs may nest at most {MaxDepth} deep.");
                return new UnitCost(null, "none", false);
            }
            var e = await EvaluateAsync(comp, await CommandOfAsync(active, ct), ctx, strict: false, ct);
            result = new UnitCost(e.Cost.CostPerUnit, "bom", e.Cost.Missing.Count > 0);
        }
        else result = new UnitCost(comp.CostRate, comp.CostRate is null ? "none" : "rate", false);
        ctx.UnitCosts[comp.Id] = result;
        return result;
    }

    /// <summary>Strict: a product the caller's branches use; otherwise any product of the company (a saved BOM may use another branch's material).</summary>
    private async Task<ProductDetail?> ProductAsync(Guid id, bool visibleOnly, CostContext ctx, CancellationToken ct)
    {
        if (!ctx.Products.TryGetValue((id, visibleOnly), out var p))
            ctx.Products[(id, visibleOnly)] = p = await products.FindAsync(id, visibleOnly, ct);
        return p;
    }

    private async Task<SaveBomCommand> CommandOfAsync(ProductBom bom, CancellationToken ct)
    {
        var lines = await db.ProductBomLines.AsNoTracking().Where(l => l.BomId == bom.Id).OrderBy(l => l.SortOrder)
            .Select(l => new SaveBomLine(l.ComponentId, l.ProductUnitId, l.Qty, l.ScrapProductId, l.ScrapQty)).ToListAsync(ct);
        var labour = await db.ProductBomLabour.AsNoTracking().Where(l => l.BomId == bom.Id).OrderBy(l => l.SortOrder)
            .Select(l => new SaveBomLabour(l.Operation, l.RateType, l.Rate, l.Hours)).ToListAsync(ct);
        var overheads = await db.ProductBomOverheads.AsNoTracking().Where(o => o.BomId == bom.Id).OrderBy(o => o.SortOrder)
            .Select(o => new SaveBomOverhead(o.Name, o.Basis, o.Value)).ToListAsync(ct);
        return new SaveBomCommand(bom.OutputQty, bom.Notes, lines, labour, overheads);
    }

    private async Task<ProductDetail> MadeAsync(Guid productId, CancellationToken ct)
    {
        var owner = await products.GetAsync(productId, ct);
        if (!ProductService.IsMade(owner.Type)) throw Invalid("Only semi-finished and finished products have a bill of materials.");
        return owner;
    }

    private static decimal Money(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);
    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static object Snapshot(ProductDetail owner, ProductBom bom, Evaluated e) => new
    {
        owner.Sku, owner.Name, bom.Version, bom.OutputQty, bom.IsActive,
        Lines = e.Lines.Select(l => $"{ProductService.Qty(l.Qty)} {l.UnitCode} {l.ComponentName}"),
        Labour = e.Labour.Select(l => $"{l.Operation} {ProductService.Qty(l.Rate)}"),
        e.Cost.Total, e.Cost.CostPerUnit,
    };

    private static ProblemException Invalid(string message) => ProblemException.BadRequest(ProductErrors.BomInvalid, message);
    private static ProblemException NotFound() => ProblemException.NotFound(ProductErrors.BomNotFound, "BOM version not found.");
}

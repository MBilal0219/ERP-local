using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts;
using EAS.PropertyERP.Modules.Products.Items;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Products.Variants;

/// <summary>A product that becomes a variant of the target: its colour / size values, one of each attribute.</summary>
public sealed record CombineItem(Guid ProductId, IReadOnlyList<Guid> ValueIds);

/// <param name="AttributeIds">The attributes the combined product varies by (colour, size…), in order.</param>
/// <param name="TargetValueIds">The target's own colour / size: its stock and history move to that variant.</param>
/// <param name="Items">The other products (usually of the same family) that become variants of the target.</param>
public sealed record CombineProductsCommand(IReadOnlyList<Guid> AttributeIds, IReadOnlyList<Guid> TargetValueIds, IReadOnlyList<CombineItem> Items);

/// <summary>
/// "Combine into one product with variants" (module 06, variants step 4): products that differ only by colour or size (the
/// old one-product-per-colour way) become variants of one product. Each keeps its SKU (now the variant's), its stock,
/// batches and documents (moved to the variant, their units matched by code and size), and its own weight, cost and base
/// prices where they differ from the target's. The merged products are then deleted; the audit log keeps what they were.
/// </summary>
/// <remarks>
/// Refused when a product has a BOM or is a material of one (production keeps its BOM per product for now), when the base
/// unit or type differs, when the target already has colours or sizes, or when a used unit has no match on the target.
/// </remarks>
public sealed class ProductCombineService(AppDbContext db, ITenantContext tenant, ProductService products, IAuditLogger audit, IClock clock)
{
    public const int MaxItems = 100;

    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid ActorId => tenant.UserId ?? Guid.Empty;

    public Task CombineAsync(Guid targetId, CombineProductsCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var target = await products.GetAsync(targetId, ct);
        if (target.Variants.Any(v => !v.IsDefault))
            throw new ProblemException(409, ProductErrors.VariantInUse, $"{target.Name} already has colours or sizes. Combine into a product without them.");
        if (c.Items.Count == 0) throw Invalid("Choose the products to combine into this one.");
        if (c.Items.Count > MaxItems) throw Invalid($"Combine at most {MaxItems} products at a time.");
        var ids = c.Items.Select(i => i.ProductId).ToList();
        if (ids.Distinct().Count() != ids.Count || ids.Contains(targetId)) throw Invalid("Each product is listed once, and not the product itself.");

        // Attributes and values: one value of each attribute per product, every combination different.
        var attributeIds = c.AttributeIds.Distinct().ToList();
        if (attributeIds.Count == 0 || attributeIds.Count != c.AttributeIds.Count || attributeIds.Count > ProductVariantService.MaxAttributes)
            throw Invalid($"Choose one to {ProductVariantService.MaxAttributes} different attributes (colour, size…).");
        var attributes = await db.VariantAttributes.AsNoTracking().Where(a => attributeIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
        if (attributes.Count != attributeIds.Count) throw Invalid("Choose attributes from Colours & sizes.");
        var values = await db.VariantAttributeValues.AsNoTracking().Where(v => attributeIds.Contains(v.AttributeId)).ToDictionaryAsync(v => v.Id, ct);
        List<VariantAttributeValue> ValuesOf(string name, IReadOnlyList<Guid> valueIds)
        {
            var chosen = valueIds.Distinct().Select(id => values.GetValueOrDefault(id) ?? throw Invalid($"{name}: choose values from Colours & sizes.")).ToList();
            if (chosen.Count != attributeIds.Count || chosen.Select(x => x.AttributeId).Distinct().Count() != attributeIds.Count)
                throw Invalid($"{name}: choose one {string.Join(", one ", attributeIds.Select(a => attributes[a].Name.ToLowerInvariant()))}.");
            return chosen.OrderBy(x => attributeIds.IndexOf(x.AttributeId)).ToList();
        }

        var targetValues = ValuesOf(target.Name, c.TargetValueIds);
        var sources = new List<(ProductDetail Product, List<VariantAttributeValue> Values)>();
        foreach (var item in c.Items)
        {
            var p = await products.GetAsync(item.ProductId, ct);
            if (p.BaseUnitId != target.BaseUnitId || p.Type != target.Type)
                throw Invalid($"{p.Name} is kept in {p.BaseUnitCode} as {p.Type}; only products of the same type and base unit ({target.BaseUnitCode}) combine.");
            if (p.Variants.Any(v => !v.IsDefault)) throw Invalid($"{p.Name} has colours or sizes of its own; it cannot become one variant.");
            sources.Add((p, ValuesOf(p.Name, item.ValueIds)));
        }
        var all = sources.Select(s => (Name: s.Product.Name, Values: s.Values)).Prepend((Name: target.Name, Values: targetValues)).ToList();
        if (all.GroupBy(x => string.Join(",", x.Values.Select(v => v.Id))).FirstOrDefault(g => g.Count() > 1) is { } twice)
            throw Invalid($"{string.Join(" and ", twice.Select(x => x.Name))} have the same {string.Join(" · ", twice.First().Values.Select(v => v.Value))}.");

        // Production keeps its BOMs per product: a product with a BOM, or a material of one, stays as it is.
        var everyId = ids.Append(targetId).ToList();
        var bom = await db.ProductBoms.AsNoTracking().Where(b => everyId.Contains(b.ProductId)).Select(b => b.ProductId).FirstOrDefaultAsync(ct);
        if (bom != Guid.Empty) throw Invalid($"{NameOf(bom)} has a bill of materials; products with BOMs do not combine yet.");
        var material = await db.ProductBomLines.AsNoTracking()
            .Where(l => ids.Contains(l.ComponentId) || (l.ScrapProductId != null && ids.Contains(l.ScrapProductId.Value)))
            .Select(l => ids.Contains(l.ComponentId) ? l.ComponentId : l.ScrapProductId!.Value).FirstOrDefaultAsync(ct);
        if (material != Guid.Empty) throw Invalid($"{NameOf(material)} is a material of a bill of materials; take it out there first.");

        // The units its lines use must exist on the target with the same size ("Gross = 144 Pcs").
        var unitMaps = new Dictionary<Guid, Dictionary<Guid, Guid>>();
        foreach (var (p, _) in sources)
        {
            var used = await db.PurchaseLines.Where(l => l.ProductId == p.Id).Select(l => l.ProductUnitId)
                .Union(db.PurchaseOrderLines.Where(l => l.ProductId == p.Id).Select(l => l.ProductUnitId))
                .Union(db.SaleLines.Where(l => l.ProductId == p.Id).Select(l => l.ProductUnitId))
                .Union(db.StockDocumentLines.Where(l => l.ProductId == p.Id).Select(l => l.ProductUnitId))
                .Union(db.Barcodes.Where(b => b.ProductId == p.Id && b.ProductUnitId != null).Select(b => b.ProductUnitId!.Value)).ToListAsync(ct);
            var map = new Dictionary<Guid, Guid>();
            foreach (var unitId in used)
            {
                var own = p.Units.First(u => u.Id == unitId);
                var match = target.Units.FirstOrDefault(u => string.Equals(u.Code, own.Code, StringComparison.OrdinalIgnoreCase) && u.FactorToBase == own.FactorToBase)
                            ?? throw Invalid($"{p.Name} has documents or pack codes in {own.Code} ({own.Definition}); give {target.Name} that unit first.");
                map[unitId] = match.Id;
            }
            unitMaps[p.Id] = map;
        }

        // SKUs: each merged product's SKU becomes its variant's; the target's variant gets "{SKU}-{codes}".
        var targetSku = $"{target.Sku}-{string.Join("-", targetValues.Select(v => v.Code))}".ToUpperInvariant();
        if (targetSku.Length > 40) throw Invalid($"The SKU {targetSku} is longer than 40 characters; shorten {target.Sku} first.");
        if (await db.ProductVariants.AnyAsync(v => v.Sku == targetSku, ct) || await db.Products.AnyAsync(p => p.Sku == targetSku, ct))
            throw new ProblemException(409, ProductErrors.ProductSkuTaken, $"The SKU {targetSku} is already used by another product or variant.");

        // Write. New variants first (merged ones under a parked SKU until their product is gone).
        var baseOf = (ProductDetail p) => p.Units.First(u => u.IsBase);
        var targetBase = baseOf(target);
        decimal? Differs(decimal? own, decimal? theirs) => own is not null && own != theirs ? own : null;
        var now = clock.UtcNow;
        var targetVariant = NewVariant(targetId, targetSku, 1, now);
        db.ProductVariants.Add(targetVariant);
        AddValues(targetVariant.Id, targetValues);
        var moved = new List<(ProductDetail Product, ProductVariant Variant, List<VariantAttributeValue> Values)>();
        for (var i = 0; i < sources.Count; i++)
        {
            var (p, chosen) = sources[i];
            var row = NewVariant(targetId, null, i + 2, now);
            (row.WeightPerPieceG, row.CostRate) = (Differs(p.WeightPerPieceG, target.WeightPerPieceG), Differs(p.CostRate, target.CostRate));
            var b = baseOf(p);
            (row.RetailPrice, row.WholesalePrice, row.DealerPrice) =
                (Differs(b.Retail, targetBase.Retail), Differs(b.Wholesale, targetBase.Wholesale), Differs(b.Dealer, targetBase.Dealer));
            row.IsActive = p.IsActive;
            db.ProductVariants.Add(row);
            AddValues(row.Id, chosen);
            moved.Add((p, row, chosen));
        }
        await db.SaveChangesAsync(ct);

        // The target's own stock and history belong to its colour / size now.
        var targetDefault = target.Variants.First(v => v.IsDefault).Id;
        await MoveVariantAsync(targetDefault, targetVariant.Id, ct);

        foreach (var (p, variant, _) in moved)
        {
            foreach (var (from, to) in unitMaps[p.Id])
            {
                await db.PurchaseLines.Where(l => l.ProductId == p.Id && l.ProductUnitId == from).ExecuteUpdateAsync(s => s.SetProperty(l => l.ProductUnitId, to), ct);
                await db.PurchaseOrderLines.Where(l => l.ProductId == p.Id && l.ProductUnitId == from).ExecuteUpdateAsync(s => s.SetProperty(l => l.ProductUnitId, to), ct);
                await db.SaleLines.Where(l => l.ProductId == p.Id && l.ProductUnitId == from).ExecuteUpdateAsync(s => s.SetProperty(l => l.ProductUnitId, to), ct);
                await db.StockDocumentLines.Where(l => l.ProductId == p.Id && l.ProductUnitId == from).ExecuteUpdateAsync(s => s.SetProperty(l => l.ProductUnitId, to), ct);
                await db.Barcodes.Where(b => b.ProductId == p.Id && b.ProductUnitId == from).ExecuteUpdateAsync(s => s.SetProperty(b => b.ProductUnitId, to), ct);
            }
            var vid = variant.Id;
            await db.StockBatches.Where(x => x.ProductId == p.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.ProductId, targetId).SetProperty(x => x.VariantId, vid), ct);
            await db.StockLedger.Where(x => x.ProductId == p.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.ProductId, targetId).SetProperty(x => x.VariantId, vid), ct);
            await db.StockDocumentLines.Where(x => x.ProductId == p.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.ProductId, targetId).SetProperty(x => x.VariantId, vid), ct);
            await db.PurchaseLines.Where(x => x.ProductId == p.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.ProductId, targetId).SetProperty(x => x.VariantId, vid), ct);
            await db.PurchaseOrderLines.Where(x => x.ProductId == p.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.ProductId, targetId).SetProperty(x => x.VariantId, vid), ct);
            await db.SaleLines.Where(x => x.ProductId == p.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.ProductId, targetId).SetProperty(x => x.VariantId, vid), ct);
            await db.Barcodes.Where(x => x.ProductId == p.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.ProductId, targetId).SetProperty(x => x.TargetId, vid), ct);   // printed labels still scan
            await db.Products.Where(x => x.Id == p.Id).ExecuteDeleteAsync(ct);   // its units, prices, specifications and default variant go with it
        }

        foreach (var (p, variant, _) in moved) variant.Sku = p.Sku;
        await db.SaveChangesAsync(ct);

        await audit.WriteAsync(new AuditEntry(AuditActions.ProductsCombined, TenantId, ActorId, "Product", targetId, new
        {
            target.Sku,
            Attributes = attributeIds.Select(a => attributes[a].Name),
            Own = new { Sku = targetSku, Name = string.Join(" · ", targetValues.Select(v => v.Value)) },
            Merged = moved.Select(m => new { m.Product.Id, m.Product.Sku, m.Product.Name, Variant = string.Join(" · ", m.Values.Select(v => v.Value)) }),
        }), ct);

        string NameOf(Guid id) => id == targetId ? target.Name : sources.First(s => s.Product.Id == id).Product.Name;
    }, ct);

    private ProductVariant NewVariant(Guid productId, string? sku, int sortOrder, DateTimeOffset now)
    {
        var id = Uuid.New();
        return new ProductVariant { Id = id, ProductId = productId, Sku = sku ?? "~" + id.ToString("N")[^20..], IsActive = true, SortOrder = sortOrder, CreatedAt = now };
    }

    private void AddValues(Guid variantId, IEnumerable<VariantAttributeValue> chosen) =>
        db.ProductVariantValues.AddRange(chosen.Select(x => new ProductVariantValue { VariantId = variantId, AttributeId = x.AttributeId, ValueId = x.Id }));

    private async Task MoveVariantAsync(Guid from, Guid to, CancellationToken ct)
    {
        await db.StockBatches.Where(x => x.VariantId == from).ExecuteUpdateAsync(s => s.SetProperty(x => x.VariantId, to), ct);
        await db.StockLedger.Where(x => x.VariantId == from).ExecuteUpdateAsync(s => s.SetProperty(x => x.VariantId, to), ct);
        await db.StockDocumentLines.Where(x => x.VariantId == from).ExecuteUpdateAsync(s => s.SetProperty(x => x.VariantId, to), ct);
        await db.PurchaseLines.Where(x => x.VariantId == from).ExecuteUpdateAsync(s => s.SetProperty(x => x.VariantId, to), ct);
        await db.PurchaseOrderLines.Where(x => x.VariantId == from).ExecuteUpdateAsync(s => s.SetProperty(x => x.VariantId, to), ct);
        await db.SaleLines.Where(x => x.VariantId == from).ExecuteUpdateAsync(s => s.SetProperty(x => x.VariantId, to), ct);
        await db.Barcodes.Where(x => x.TargetType == BarcodeTargetType.Variant && x.TargetId == from).ExecuteUpdateAsync(s => s.SetProperty(x => x.TargetId, to), ct);
    }

    private static ProblemException Invalid(string message) => ProblemException.BadRequest(ProductErrors.VariantInvalid, message);
}

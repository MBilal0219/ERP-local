using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts;
using EAS.PropertyERP.Modules.Products.Items;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Products.Variants;

/// <param name="Id">Null = a new variant.</param>
/// <param name="ValueIds">One value of each of the product's attributes.</param>
/// <param name="Sku">Empty = "{product SKU}-{value codes}" ("MM-H-RD-12").</param>
/// <param name="WeightPerPieceG">Overrides: null = the product's. Prices are per base unit.</param>
public sealed record SaveVariant(
    Guid? Id, IReadOnlyList<Guid> ValueIds, string? Sku, bool IsActive = true, decimal? WeightPerPieceG = null, decimal? CostRate = null,
    decimal? RetailPrice = null, decimal? WholesalePrice = null, decimal? DealerPrice = null);

/// <param name="AttributeIds">The attributes the product's variants use, in order (at most <see cref="ProductVariantService.MaxAttributes"/>).</param>
public sealed record SaveVariantsCommand(IReadOnlyList<Guid> AttributeIds, IReadOnlyList<SaveVariant> Variants);

/// <summary>
/// A product's colours and sizes (module 06, variants under one product, step 2). The whole list is saved at once: a variant
/// left out is removed, unless stock or a document points at it (switch it off instead); a used variant keeps its values.
/// The default variant is not in the list: it stays, hidden, for stock entered before the product had variants.
/// </summary>
public sealed class ProductVariantService(AppDbContext db, ITenantContext tenant, ProductService products, IAuditLogger audit, IClock clock)
{
    public const int MaxAttributes = 3;
    public const int MaxVariants = 500;

    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid ActorId => tenant.UserId ?? Guid.Empty;

    public Task SaveAsync(Guid productId, SaveVariantsCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var product = await products.GetAsync(productId, ct);   // visible to the caller, else 404
        var attributeIds = c.AttributeIds.Distinct().ToList();
        if (attributeIds.Count != c.AttributeIds.Count) throw Invalid("An attribute is listed twice.");
        if (attributeIds.Count > MaxAttributes) throw Invalid($"A product can use at most {MaxAttributes} attributes (e.g. colour, size and finish).");
        if (c.Variants.Count > MaxVariants) throw Invalid($"A product can have at most {MaxVariants} variants.");
        if (attributeIds.Count == 0 && c.Variants.Count > 0) throw Invalid("Choose the attributes (colour, size…) first.");

        var attributes = await db.VariantAttributes.AsNoTracking().Where(a => attributeIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
        if (attributes.Count != attributeIds.Count) throw Invalid("Choose attributes from Colours & sizes.");
        var values = await db.VariantAttributeValues.AsNoTracking().Where(v => attributeIds.Contains(v.AttributeId)).ToDictionaryAsync(v => v.Id, ct);

        var existing = await db.ProductVariants.Where(v => v.ProductId == productId && !v.IsDefault).ToListAsync(ct);
        var existingValues = (await db.ProductVariantValues.AsNoTracking().Where(v => existing.Select(e => e.Id).Contains(v.VariantId)).ToListAsync(ct))
            .ToLookup(v => v.VariantId);
        var used = (await products.UsedVariantsAsync(existing.Select(e => e.Id).ToList(), ct)).ToHashSet();
        var wasActive = existing.Where(e => e.IsActive).Select(e => e.Id).ToHashSet();

        // Check every row before writing anything.
        var planned = new List<(ProductVariant? Row, SaveVariant Input, List<VariantAttributeValue> Values, string Sku)>();
        foreach (var v in c.Variants)
        {
            var chosen = v.ValueIds.Distinct().Select(id => values.GetValueOrDefault(id) ?? throw Invalid("Choose values from Colours & sizes.")).ToList();
            if (chosen.Count != attributeIds.Count || chosen.Select(x => x.AttributeId).Distinct().Count() != attributeIds.Count)
                throw Invalid($"Each variant has one value of each attribute ({string.Join(", ", attributeIds.Select(a => attributes[a].Name))}).");
            chosen = chosen.OrderBy(x => attributeIds.IndexOf(x.AttributeId)).ToList();
            var label = string.Join(" · ", chosen.Select(x => x.Value));

            ProductVariant? row = null;
            if (v.Id is { } id)
            {
                row = existing.FirstOrDefault(e => e.Id == id) ?? throw Invalid($"{label}: this variant is not one of the product's.");
                var before = existingValues[id].Select(x => x.ValueId).Order().ToList();
                if (used.Contains(id) && !before.SequenceEqual(chosen.Select(x => x.Id).Order()))
                    throw new ProblemException(409, ProductErrors.VariantInUse, $"{label}: a variant with stock or documents keeps its colour and size. Add a new variant instead.");
            }
            else if (chosen.Any(x => !x.IsActive))
            {
                throw Invalid($"{label}: {chosen.First(x => !x.IsActive).Value} is switched off in Colours & sizes.");
            }

            var sku = (string.IsNullOrWhiteSpace(v.Sku) ? $"{product.Sku}-{string.Join("-", chosen.Select(x => x.Code))}" : v.Sku.Trim()).ToUpperInvariant();
            if (sku.Length > 40) throw Invalid($"{label}: the SKU {sku} is longer than 40 characters; type a shorter one.");
            if (v.WeightPerPieceG is <= 0 || v.CostRate is < 0 || v.RetailPrice is < 0 || v.WholesalePrice is < 0 || v.DealerPrice is < 0)
                throw Invalid($"{label}: the weight must be above 0 and prices cannot be below 0.");
            planned.Add((row, v, chosen, sku));
        }

        var combos = planned.GroupBy(p => string.Join(",", p.Values.Select(x => x.Id))).FirstOrDefault(g => g.Count() > 1);
        if (combos is not null) throw Invalid($"{string.Join(" · ", combos.First().Values.Select(x => x.Value))} is listed twice.");
        var skus = planned.GroupBy(p => p.Sku).FirstOrDefault(g => g.Count() > 1);
        if (skus is not null) throw Invalid($"Two variants have the SKU {skus.Key}.");
        var mine = existing.Select(e => e.Id).ToList();
        var wanted = planned.Select(p => p.Sku).ToList();
        var taken = await db.ProductVariants.Where(v => wanted.Contains(v.Sku) && !mine.Contains(v.Id)).Select(v => v.Sku).FirstOrDefaultAsync(ct)
                    ?? await db.Products.Where(p => wanted.Contains(p.Sku)).Select(p => p.Sku).FirstOrDefaultAsync(ct);
        if (taken is not null) throw new ProblemException(409, ProductErrors.ProductSkuTaken, $"The SKU {taken} is already used by another product or variant.");

        var kept = planned.Where(p => p.Row is not null).Select(p => p.Row!.Id).ToHashSet();
        if (existing.FirstOrDefault(e => !kept.Contains(e.Id) && used.Contains(e.Id)) is { } gone)
            throw new ProblemException(409, ProductErrors.VariantInUse,
                $"{gone.Sku} has stock or documents. Switch it off instead of removing it.");

        // Write: removed first, kept SKUs parked so swaps never clash with the unique index, then the rows.
        var removedIds = existing.Where(e => !kept.Contains(e.Id)).Select(e => e.Id).ToList();
        if (removedIds.Count > 0) await db.Barcodes.Where(b => removedIds.Contains(b.TargetId)).ExecuteDeleteAsync(ct);   // an unused variant's codes go with it
        db.ProductVariants.RemoveRange(existing.Where(e => !kept.Contains(e.Id)));
        foreach (var e in existing.Where(e => kept.Contains(e.Id))) e.Sku = "~" + e.Id.ToString("N")[^20..];
        await db.SaveChangesAsync(ct);
        for (var i = 0; i < planned.Count; i++)
        {
            var (row, v, chosen, sku) = planned[i];
            if (row is null)
            {
                row = new ProductVariant { Id = Uuid.New(), ProductId = productId, CreatedAt = clock.UtcNow };
                db.ProductVariants.Add(row);
            }
            (row.Sku, row.IsActive, row.SortOrder) = (sku, v.IsActive, i + 1);
            (row.WeightPerPieceG, row.CostRate) = (v.WeightPerPieceG, v.CostRate);
            (row.RetailPrice, row.WholesalePrice, row.DealerPrice) = (v.RetailPrice, v.WholesalePrice, v.DealerPrice);
            await db.ProductVariantValues.Where(x => x.VariantId == row.Id).ExecuteDeleteAsync(ct);
            db.ProductVariantValues.AddRange(chosen.Select(x => new ProductVariantValue { VariantId = row.Id, AttributeId = x.AttributeId, ValueId = x.Id }));
        }
        await db.SaveChangesAsync(ct);

        await audit.WriteAsync(new AuditEntry(AuditActions.ProductVariantsSaved, TenantId, ActorId, "Product", productId, new
        {
            product.Sku,
            Attributes = attributeIds.Select(a => attributes[a].Name),
            Variants = planned.Select(p => new { p.Sku, Name = string.Join(" · ", p.Values.Select(x => x.Value)), p.Input.IsActive }),
            Removed = existing.Where(e => !kept.Contains(e.Id)).Select(e => e.Sku),
            SwitchedOff = planned.Where(p => p.Row is not null && wasActive.Contains(p.Row.Id) && !p.Input.IsActive).Select(p => p.Sku),
        }), ct);
    }, ct);

    private static ProblemException Invalid(string message) => ProblemException.BadRequest(ProductErrors.VariantInvalid, message);
}

using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Products.Variants;

/// <summary>A variant as lines show it. Name: "Red · 1/2"", null for a default variant.</summary>
public sealed record VariantLabel(Guid Id, Guid ProductId, string Sku, string? Name, bool IsDefault);

/// <summary>Finds and checks the variant a stock, purchase or sale line points at (module 06, variants under one product).</summary>
public static class VariantLookup
{
    /// <summary>
    /// The variant for a line: the one chosen, which must be an active variant of the product (its default variant may still
    /// be chosen to move old stock), else the product's default variant. A product with colours or sizes needs a choice.
    /// </summary>
    public static async Task<Guid> VariantForLineAsync(this AppDbContext db, Guid productId, Guid? variantId, CancellationToken ct = default)
    {
        if (variantId is { } chosen)
            return await db.ProductVariants.AnyAsync(v => v.Id == chosen && v.ProductId == productId && (v.IsActive || v.IsDefault), ct)
                ? chosen
                : throw ProblemException.BadRequest(ProductErrors.VariantNotFound, "Choose a variant of this product.");
        var variants = await db.ProductVariants.Where(v => v.ProductId == productId && (v.IsDefault || v.IsActive))
            .Select(v => new { v.Id, v.IsDefault }).ToListAsync(ct);
        if (variants.Any(v => !v.IsDefault))
        {
            var name = await db.Products.Where(p => p.Id == productId).Select(p => p.Name).FirstOrDefaultAsync(ct);
            throw ProblemException.BadRequest(ProductErrors.VariantRequired, $"{name} has colours or sizes: choose which one.");
        }
        return variants.Select(v => (Guid?)v.Id).FirstOrDefault()
               ?? throw ProblemException.NotFound(ProductErrors.VariantNotFound, "This product has no default variant.");
    }

    /// <summary>Labels of variants by id: SKU and "Red · 1/2"" (attributes in their sort order).</summary>
    public static async Task<Dictionary<Guid, VariantLabel>> VariantLabelsAsync(this AppDbContext db, IEnumerable<Guid> ids, CancellationToken ct = default)
    {
        var list = ids.Distinct().ToList();
        var variants = await db.ProductVariants.AsNoTracking().Where(v => list.Contains(v.Id))
            .Select(v => new { v.Id, v.ProductId, v.Sku, v.IsDefault }).ToListAsync(ct);
        var values = (await (from vv in db.ProductVariantValues.AsNoTracking()
                             join a in db.VariantAttributes on vv.AttributeId equals a.Id
                             join x in db.VariantAttributeValues on vv.ValueId equals x.Id
                             where list.Contains(vv.VariantId)
                             orderby a.SortOrder, a.Name
                             select new { vv.VariantId, x.Value }).ToListAsync(ct))
            .ToLookup(x => x.VariantId, x => x.Value);
        return variants.ToDictionary(v => v.Id, v => new VariantLabel(v.Id, v.ProductId, v.Sku,
            v.IsDefault ? null : string.Join(" · ", values[v.Id]) is { Length: > 0 } n ? n : null, v.IsDefault));
    }
}

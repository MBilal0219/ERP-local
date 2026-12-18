using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Products.Variants;

/// <summary>Finds and checks the variant a stock, purchase or sale line points at (module 06, variants under one product).</summary>
public static class VariantLookup
{
    /// <summary>
    /// The variant for a line: the one chosen, which must be an active variant of the product, else the product's default
    /// variant (a product without colours or sizes has only that one).
    /// </summary>
    public static async Task<Guid> VariantForLineAsync(this AppDbContext db, Guid productId, Guid? variantId, CancellationToken ct = default)
    {
        if (variantId is { } chosen)
            return await db.ProductVariants.AnyAsync(v => v.Id == chosen && v.ProductId == productId && v.IsActive, ct)
                ? chosen
                : throw ProblemException.BadRequest(ProductErrors.VariantNotFound, "Choose a variant of this product.");
        return await db.ProductVariants.Where(v => v.ProductId == productId && v.IsDefault).Select(v => (Guid?)v.Id).FirstOrDefaultAsync(ct)
               ?? throw ProblemException.NotFound(ProductErrors.VariantNotFound, "This product has no default variant.");
    }
}

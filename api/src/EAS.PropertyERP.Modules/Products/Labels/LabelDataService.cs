using System.Globalization;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Products.Items;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Products.Labels;

/// <summary>
/// What a label prints for an item (module 06b): the designer's live preview now, the Print labels screen in step 3.
/// Prices are the pack's (a dozen's price on a dozen's label), with the variant's own price when it has one.
/// </summary>
public sealed class LabelDataService(AppDbContext db, ITenantContext tenant, ProductService products)
{
    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();

    /// <summary>
    /// The label of one variant (and pack). Without a variant: an item that has a code, else any active item, so the
    /// designer always shows something real. Null when the company has no products yet.
    /// </summary>
    public async Task<LabelData?> ForVariantAsync(Guid? variantId, Guid? productUnitId, CancellationToken ct = default, Guid? batchId = null)
    {
        var target = variantId is { } id
            ? await db.ProductVariants.AsNoTracking().Where(v => v.Id == id).Select(v => new { v.Id, v.ProductId }).FirstOrDefaultAsync(ct)
            : await (from b in db.Barcodes.AsNoTracking()
                     join v in db.ProductVariants.AsNoTracking() on b.TargetId equals v.Id
                     where b.TargetType == BarcodeTargetType.Variant && b.IsActive && b.IsPrimary && b.ProductUnitId == null && v.IsActive
                     orderby b.CreatedAt
                     select new { v.Id, v.ProductId }).FirstOrDefaultAsync(ct)
              ?? await db.ProductVariants.AsNoTracking().Where(v => v.IsActive)
                     .OrderBy(v => v.IsDefault).ThenBy(v => v.Sku).Select(v => new { v.Id, v.ProductId }).FirstOrDefaultAsync(ct);
        if (target is null) return null;

        var product = await products.GetAsync(target.ProductId, ct);
        var variant = product.Variants.FirstOrDefault(v => v.Id == target.Id) ?? product.Variants.First(v => v.IsDefault);
        if (variantId is null && variant.IsDefault && product.Variants.FirstOrDefault(v => !v.IsDefault && v.IsActive) is { } first) variant = first;
        var unit = product.Units.FirstOrDefault(u => u.Id == productUnitId && u.IsActive) ?? product.Units.First(u => u.IsBase);
        var price = await products.ConvertToBaseAsync(product.Id, unit.Id, 1, variant.Id, ct);

        var code = await db.Barcodes.AsNoTracking()
            .Where(b => b.TargetType == BarcodeTargetType.Variant && b.TargetId == variant.Id && b.IsActive && b.ProductUnitId == (unit.IsBase ? null : unit.Id))
            .OrderByDescending(b => b.IsPrimary).ThenBy(b => b.CreatedAt).Select(b => new { b.Code, b.Symbology }).FirstOrDefaultAsync(ct);
        // a chosen batch (a purchase or stock receipt prints its own), else the latest of this item
        var batch = await db.StockBatches.AsNoTracking().Where(b => b.VariantId == variant.Id && (batchId == null || b.Id == batchId))
            .OrderByDescending(b => b.ReceivedDate).Select(b => new { b.BatchNo, b.ReceivedDate }).FirstOrDefaultAsync(ct);
        var company = await CompanyAsync(ct);
        var store = await db.Stores.AsNoTracking().OrderBy(s => s.Name).Select(s => s.Name).FirstOrDefaultAsync(ct);

        var fields = new Dictionary<string, string?>
        {
            [LabelFields.Name] = product.Name,
            [LabelFields.NameUr] = product.NameUr,
            [LabelFields.Sku] = variant.Sku,
            [LabelFields.Code] = code?.Code ?? variant.Sku,
            [LabelFields.Unit] = unit.Code,
            [LabelFields.Pack] = unit.IsBase ? $"1 {unit.Code}" : $"{unit.Code} · {Number(price.BaseQty)} {product.BaseUnitCode}",
            [LabelFields.Qty] = "1",
            [LabelFields.Price] = Money(price.RetailRate),
            [LabelFields.Wholesale] = Money(price.WholesaleRate),
            [LabelFields.Dealer] = Money(price.DealerRate),
            [LabelFields.Batch] = batch?.BatchNo,
            [LabelFields.Date] = (batch?.ReceivedDate ?? DateOnly.FromDateTime(DateTime.Today)).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
            [LabelFields.Store] = store,
            [LabelFields.Company] = company.Name,
            [LabelFields.BranchPhone] = company.Phone,
            [LabelFields.Variant] = variant.IsDefault ? null : variant.Name,
        };
        foreach (var a in product.Attributes) fields[LabelFields.AttributePrefix + a.Name] = a.Value;
        foreach (var v in variant.Values) fields[LabelFields.AttributePrefix + v.Attribute] = v.Value;

        var title = variant.IsDefault || variant.Name is null ? product.Name : $"{product.Name} · {variant.Name}";
        if (!unit.IsBase) title += $" · {unit.Code}";
        return new LabelData(title, fields, code?.Code ?? variant.Sku, code?.Symbology ?? BarcodeSymbology.Code128);
    }

    /// <summary>The company's name and the head office phone (labels and QR contact cards).</summary>
    public async Task<(string Name, string? Phone)> CompanyAsync(CancellationToken ct = default)
    {
        var name = await db.Tenants.AsNoTracking().Where(t => t.Id == TenantId).Select(t => t.Name).FirstOrDefaultAsync(ct) ?? "";
        var phone = await db.Branches.AsNoTracking().OrderByDescending(b => b.Code == Branch.HeadOfficeCode).ThenBy(b => b.Code)
            .Select(b => b.Phone).FirstOrDefaultAsync(ct);
        return (name, phone);
    }

    private static string? Money(decimal? value) => value?.ToString(value % 1 == 0 ? "#,0" : "#,0.00", CultureInfo.InvariantCulture);

    private static string Number(decimal value) => value.ToString("0.######", CultureInfo.InvariantCulture);
}

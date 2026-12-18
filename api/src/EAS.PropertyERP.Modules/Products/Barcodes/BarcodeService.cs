using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts;
using EAS.PropertyERP.Modules.Products.Items;
using EAS.PropertyERP.Modules.Products.Variants;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Products.Barcodes;

/// <summary>A code of a product. Variant name null = the default variant; unit null = one base unit.</summary>
public sealed record BarcodeItem(
    Guid Id, Guid VariantId, string VariantSku, string? VariantName, Guid? ProductUnitId, string? UnitCode, decimal Qty, string Code,
    BarcodeSymbology Symbology, BarcodeSource Source, bool IsPrimary, bool IsActive, DateTimeOffset CreatedAt);

/// <param name="Code">Empty = made by the company's number rule.</param>
/// <param name="Symbology">Empty = Code 128 for a typed code, the rule's type for a made one.</param>
public sealed record AddBarcodeCommand(Guid VariantId, Guid? ProductUnitId, string? Code, BarcodeSymbology? Symbology, BarcodeSource Source);

/// <summary>What a scanned code is: the product, its variant, and for a pack code the unit and how many base units it holds.</summary>
public sealed record BarcodeHit(
    string Code, Guid ProductId, string ProductName, Guid VariantId, string Sku, string? VariantName, bool IsDefault, Guid? ProductUnitId,
    string? UnitCode, decimal Qty);

/// <summary>
/// Codes on items (module 06b step 1): several per variant (own, supplier's, one per pack), made by the company's number rule
/// or typed, unique in the company. Every scan in the ERP asks <see cref="LookupAsync"/>.
/// </summary>
public sealed class BarcodeService(
    AppDbContext db, ITenantContext tenant, ProductService products, BarcodeSettingsService settings, IAuditLogger audit, IClock clock)
{
    public const int MaxGenerate = 5000;

    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid ActorId => tenant.UserId ?? Guid.Empty;

    /// <summary>An active code of a visible product; a product or variant SKU also counts (one base unit). 404 otherwise.</summary>
    public async Task<BarcodeHit> LookupAsync(string? code, CancellationToken ct = default)
    {
        var text = code?.Trim() ?? "";
        if (text.Length is 0 or > BarcodeRules.MaxLength) throw Miss(text);
        var row = await db.Barcodes.AsNoTracking()
            .FirstOrDefaultAsync(b => b.Code == text && b.IsActive && b.TargetType == BarcodeTargetType.Variant && b.ProductId != null, ct);
        if (row is null)
        {
            try
            {
                var sku = await products.LookupAsync(text, ct);
                return new BarcodeHit(text, sku.ProductId, sku.ProductName, sku.VariantId, sku.Sku, sku.VariantName, sku.IsDefault, null, null, 1);
            }
            catch (ProblemException ex) when (ex.Status == 404)
            {
                throw Miss(text);
            }
        }
        ProductDetail product;
        try { product = await products.GetAsync(row.ProductId!.Value, ct); }
        catch (ProblemException ex) when (ex.Status == 404) { throw Miss(text); }
        var variant = product.Variants.FirstOrDefault(v => v.Id == row.TargetId && (v.IsActive || v.IsDefault));
        if (!product.IsActive || variant is null) throw Miss(text);
        var unit = row.ProductUnitId is { } uid ? product.Units.FirstOrDefault(u => u.Id == uid && u.IsActive) : null;
        if (row.ProductUnitId is not null && unit is null) throw Miss(text);
        return new BarcodeHit(row.Code, product.Id, product.Name, variant.Id, variant.Sku, variant.Name, variant.IsDefault, unit?.Id, unit?.Code, row.Qty);
    }

    public async Task<IReadOnlyList<BarcodeItem>> ListAsync(Guid productId, CancellationToken ct = default)
    {
        var product = await products.GetAsync(productId, ct);
        var rows = await db.Barcodes.AsNoTracking().Where(b => b.ProductId == productId && b.TargetType == BarcodeTargetType.Variant)
            .OrderBy(b => b.CreatedAt).ToListAsync(ct);
        return rows.Select(b => ToItem(product, b)).Where(i => i is not null).Select(i => i!).ToList();
    }

    private static BarcodeItem? ToItem(ProductDetail product, Barcode b)
    {
        var variant = product.Variants.FirstOrDefault(v => v.Id == b.TargetId);
        if (variant is null) return null;
        var unit = b.ProductUnitId is { } uid ? product.Units.FirstOrDefault(u => u.Id == uid) : null;
        return new BarcodeItem(b.Id, variant.Id, variant.Sku, variant.Name, b.ProductUnitId, unit?.Code, b.Qty, b.Code, b.Symbology, b.Source,
            b.IsPrimary, b.IsActive, b.CreatedAt);
    }

    public Task<BarcodeItem> AddAsync(Guid productId, AddBarcodeCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var product = await products.GetAsync(productId, ct);
        var variant = product.Variants.FirstOrDefault(v => v.Id == c.VariantId) ?? throw Invalid("Choose one of the product's variants.");
        if (!variant.IsDefault && !variant.IsActive) throw Invalid($"{variant.Sku} is switched off; switch it on first.");
        var unit = c.ProductUnitId is { } uid
            ? product.Units.FirstOrDefault(u => u.Id == uid && u.IsActive) ?? throw Invalid("Choose one of the product's units.")
            : null;
        if (unit is { IsBase: true }) unit = null;
        if (!Enum.IsDefined(c.Source)) throw Invalid("Say where the code comes from.");

        Barcode row;
        if (string.IsNullOrWhiteSpace(c.Code))
        {
            var rules = await settings.TrackedAsync(ct);
            row = await MakeAsync(rules, product, variant, unit, ct);
        }
        else
        {
            var symbology = c.Symbology ?? BarcodeSymbology.Code128;
            if (!Enum.IsDefined(symbology)) throw Invalid("Choose the code type.");
            var code = BarcodeRules.Normalize(symbology, c.Code, out var error) ?? throw Invalid(error!);
            await EnsureFreeAsync(code, variant.Id, ct);
            row = NewRow(product.Id, variant.Id, unit, product, variant, code, symbology, c.Source);
        }
        row.IsPrimary = !await db.Barcodes.AnyAsync(b => b.TargetId == variant.Id && b.ProductUnitId == row.ProductUnitId && b.IsPrimary && b.IsActive, ct);
        db.Barcodes.Add(row);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.BarcodeAdded, TenantId, ActorId, "Barcode", row.Id,
            new { row.Code, Symbology = row.Symbology.ToString(), Source = row.Source.ToString(), variant.Sku, Unit = unit?.Code }), ct);
        return ToItem(product, row)!;
    }, ct);

    /// <summary>Primary: the code labels print. Off: an old label still says what it was, but scans no longer find it.</summary>
    public Task<BarcodeItem> UpdateAsync(Guid id, bool isPrimary, bool isActive, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var row = await db.Barcodes.FirstOrDefaultAsync(b => b.Id == id && b.TargetType == BarcodeTargetType.Variant, ct)
                  ?? throw ProblemException.NotFound(BarcodeErrors.NotFound, "Code not found.");
        var product = await products.GetAsync(row.ProductId!.Value, ct);
        if (isPrimary && !isActive) throw Invalid("A switched-off code cannot be the one labels print.");
        if (isPrimary && !row.IsPrimary)
            await db.Barcodes.Where(b => b.TargetId == row.TargetId && b.ProductUnitId == row.ProductUnitId && b.Id != row.Id && b.IsPrimary)
                .ExecuteUpdateAsync(s => s.SetProperty(b => b.IsPrimary, false), ct);
        var before = new { row.IsPrimary, row.IsActive };
        (row.IsPrimary, row.IsActive) = (isPrimary, isActive);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.BarcodeChanged, TenantId, ActorId, "Barcode", row.Id,
            new { row.Code, before, after = new { isPrimary, isActive } }), ct);
        return ToItem(product, row)!;
    }, ct);

    /// <summary>
    /// A code for every item that has none (module 06b §3 "existing items in one go"): each active variant of a product with
    /// colours or sizes, else its default variant. Returns how many codes were made.
    /// </summary>
    public Task<int> GenerateAsync(Guid? productId, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        List<Guid> ids = productId is { } one
            ? [(await products.GetAsync(one, ct)).Id]
            : (await products.ListAsync(null, null, null, null, includeInactive: false, ct)).Select(p => p.Id).ToList();
        var rules = await settings.TrackedAsync(ct);
        var coded = (await db.Barcodes.AsNoTracking().Where(b => b.TargetType == BarcodeTargetType.Variant && b.IsActive && b.ProductUnitId == null)
            .Select(b => b.TargetId).ToListAsync(ct)).ToHashSet();
        var made = new List<Barcode>();
        foreach (var id in ids)
        {
            var product = await products.GetAsync(id, ct);
            var own = product.Variants.Where(v => !v.IsDefault && v.IsActive).ToList();
            foreach (var variant in own.Count > 0 ? own : product.Variants.Where(v => v.IsDefault))
            {
                if (coded.Contains(variant.Id)) continue;
                if (made.Count >= MaxGenerate) throw Invalid($"At most {MaxGenerate} codes at a time; run it again for the rest.");
                var row = await MakeAsync(rules, product, variant, null, ct, made);
                row.IsPrimary = true;
                db.Barcodes.Add(row);
                made.Add(row);
            }
        }
        await db.SaveChangesAsync(ct);
        if (made.Count > 0)
            await audit.WriteAsync(new AuditEntry(AuditActions.BarcodesGenerated, TenantId, ActorId, "Barcode", productId ?? TenantId,
                new { Count = made.Count, First = made[0].Code, Last = made[^1].Code }), ct);
        return made.Count;
    }, ct);

    /// <summary>A new code by the number rule; takes the next sequence number when the rule uses one, and steps past taken codes.</summary>
    private async Task<Barcode> MakeAsync(BarcodeSettings rules, ProductDetail product, ProductVariantItem variant, ProductUnitItem? unit,
        CancellationToken ct, IReadOnlyList<Barcode>? pending = null)
    {
        var context = await ContextAsync(product, variant, unit, ct);
        var ean = rules.ItemSymbology == BarcodeSymbology.Ean13;
        var seqBased = ean || BarcodeRules.UsesSeq(rules.ItemPattern);
        for (var attempt = 0; attempt < 1000; attempt++)
        {
            string code;
            if (ean)
            {
                code = BarcodeRules.Ean13(rules.Gs1Prefix, rules.NextSeq, out var error) ?? throw Invalid(error!);
            }
            else
            {
                code = BarcodeRules.Expand(rules.ItemPattern, rules.Prefix, context, rules.NextSeq);
                if (!seqBased && attempt > 0) code = $"{code}-{attempt + 1}";
                code = BarcodeRules.Normalize(BarcodeSymbology.Code128, code, out var error) ?? throw Invalid($"The number rule makes \"{code}\": {error}");
            }
            if (seqBased) rules.NextSeq++;
            if (pending?.Any(b => b.Code == code) == true || !await IsFreeAsync(code, variant.Id, ct)) continue;
            return NewRow(product.Id, variant.Id, unit, product, variant, code, ean ? BarcodeSymbology.Ean13 : BarcodeSymbology.Code128, BarcodeSource.Generated);
        }
        throw Invalid("Could not make a free code with the number rule; change it in Barcode settings.");
    }

    internal async Task<BarcodeContext> ContextAsync(ProductDetail product, ProductVariantItem variant, ProductUnitItem? unit, CancellationToken ct)
    {
        var category = product.CategoryId is { } cid ? await db.ProductCategories.AsNoTracking().Where(c => c.Id == cid).Select(c => c.Name).FirstOrDefaultAsync(ct) : null;
        return new BarcodeContext(variant.Sku, category, product.FamilyName, unit?.Code, clock.UtcNow.Year);
    }

    private Barcode NewRow(Guid productId, Guid variantId, ProductUnitItem? unit, ProductDetail product, ProductVariantItem variant, string code,
        BarcodeSymbology symbology, BarcodeSource source) => new()
    {
        Id = Uuid.New(), TenantId = TenantId, TargetType = BarcodeTargetType.Variant, TargetId = variantId, ProductId = productId,
        ProductUnitId = unit?.Id, Qty = unit is null ? 1 : ProductService.FactorFor(product, unit, variant), Code = code, Symbology = symbology,
        Source = source, IsActive = true, CreatedAt = clock.UtcNow, CreatedByUserId = ActorId,
    };

    /// <summary>Free: no code has it, and it is not another item's SKU (its own SKU is fine: scanning it finds the same item).</summary>
    private async Task<bool> IsFreeAsync(string code, Guid variantId, CancellationToken ct) =>
        !await db.Barcodes.AnyAsync(b => b.Code == code, ct)
        && !await db.ProductVariants.AnyAsync(v => v.Sku == code && v.Id != variantId, ct);

    private async Task EnsureFreeAsync(string code, Guid variantId, CancellationToken ct)
    {
        if (await IsFreeAsync(code, variantId, ct)) return;
        var owner = await db.Barcodes.AsNoTracking().Where(b => b.Code == code).Select(b => (Guid?)b.TargetId).FirstOrDefaultAsync(ct)
                    ?? await db.ProductVariants.AsNoTracking().Where(v => v.Sku == code).Select(v => (Guid?)v.Id).FirstOrDefaultAsync(ct);
        var label = owner is { } o ? (await db.VariantLabelsAsync([o], ct)).GetValueOrDefault(o) : null;
        throw new ProblemException(409, BarcodeErrors.Taken, label is null ? $"{code} is already used." : $"{code} is already the code of {label.Sku}.");
    }

    private static ProblemException Invalid(string message) => ProblemException.BadRequest(BarcodeErrors.Invalid, message);

    private static ProblemException Miss(string code) => ProblemException.NotFound(BarcodeErrors.NotFound, $"Nothing has the code {code}.");
}

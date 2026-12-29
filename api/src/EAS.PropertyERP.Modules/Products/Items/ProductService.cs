using System.Globalization;
using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts;
using EAS.PropertyERP.Modules.Company.Series;
using EAS.PropertyERP.Modules.Products.Catalog;
using EAS.PropertyERP.Modules.Products.Variants;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Products.Items;

/// <summary>
/// Products and variants with their unit grid (ERP modules 05–06; eas-accounts M172 UOM_Item_Save rules).
/// <list type="bullet">
/// <item>Stock is kept in the base unit, a standard unit of the master. Every other row converts to it.</item>
/// <item>A standard row uses the master's factor, or the product's own override ("1 MON = 42 KG") when the master unit allows it.</item>
/// <item>A packing is the product's own unit ("Packet of 500 = 500 Pcs"), defined by a unit or a packing listed above it, and keeps
///       a fixed factor in its group's smallest unit.</item>
/// <item>Weight and count units mix only through the product's weight per piece (38 g a piece: 1 KG ≈ 26.3 Pcs).</item>
/// <item>A product listed for some branches is seen only by them; with no branches it is seen by all.</item>
/// </list>
/// </summary>
public sealed class ProductService(
    AppDbContext db, ITenantContext tenant, IBranchScope branches, CatalogService catalog, SeriesService series, IAuditLogger audit, IClock clock,
    Company.FormDesign.FormDesignService formDesign)
{
    /// <summary>The item master's key in the Form Designer.</summary>
    public const string ProductFormKey = "product";

    /// <summary>Base quantities keep 3 decimals (module 05), so KG works.</summary>
    public const int BaseQtyDecimals = 3;

    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid ActorId => tenant.UserId ?? Guid.Empty;

    // ------------------------------------------------------------------ read

    public async Task<IReadOnlyList<ProductListItem>> ListAsync(
        ProductType? type, Guid? categoryId, Guid? familyId, string? search, bool includeInactive, CancellationToken ct = default)
    {
        var categories = await catalog.ListCategoriesAsync(ct);
        var query = await VisibleAsync(ct);
        if (!includeInactive) query = query.Where(p => p.IsActive);
        if (type is { } t) query = query.Where(p => p.Type == t);
        if (familyId is { } fid) query = query.Where(p => p.FamilyId == fid);
        if (categoryId is { } cid)
        {
            // A category includes its sub-categories.
            var path = categories.FirstOrDefault(c => c.Id == cid)?.Path;
            var ids = categories.Where(c => c.Id == cid || (path != null && c.Path.StartsWith(path + CatalogService.PathSeparator, StringComparison.Ordinal)))
                .Select(c => c.Id).ToList();
            query = query.Where(p => p.CategoryId != null && ids.Contains(p.CategoryId.Value));
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            query = query.Where(p => p.Name.Contains(s) || p.Sku.Contains(s) || (p.NameUr != null && p.NameUr.Contains(s))
                                     || db.ProductVariants.Any(v => v.ProductId == p.Id && v.Sku.Contains(s))
                                     || db.Barcodes.Any(b => b.Code == s && (b.ProductId == p.Id || b.TargetId == p.Id)));
        }
        var products = await query.OrderBy(p => p.Name).ToListAsync(ct);
        var ids2 = products.Select(p => p.Id).ToList();
        var units = (await db.ProductUnits.AsNoTracking().Where(u => ids2.Contains(u.ProductId)).ToListAsync(ct)).ToLookup(u => u.ProductId);
        var unitIds = units.SelectMany(g => g).Select(u => u.Id).ToList();
        var prices = (await db.ProductUnitPrices.AsNoTracking().Where(x => unitIds.Contains(x.ProductUnitId)).ToListAsync(ct)).ToLookup(x => x.ProductUnitId);
        var productBranches = (await db.ProductBranches.AsNoTracking().Where(b => ids2.Contains(b.ProductId)).ToListAsync(ct)).ToLookup(b => b.ProductId);
        var master = await db.MeasureUnits.AsNoTracking().ToDictionaryAsync(u => u.Id, ct);
        var paths = categories.ToDictionary(c => c.Id, c => c.Path);
        var families = await db.ProductFamilies.AsNoTracking().ToDictionaryAsync(f => f.Id, f => f.Name, ct);
        var variantCounts = await db.ProductVariants.Where(v => ids2.Contains(v.ProductId) && !v.IsDefault && v.IsActive).GroupBy(v => v.ProductId)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var vendorIds = products.Where(p => p.PreferredVendorId != null).Select(p => p.PreferredVendorId!.Value).Distinct().ToList();
        var vendors = await db.Parties.AsNoTracking().Where(x => vendorIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        var codes = (await db.Barcodes.AsNoTracking().Where(b => b.IsActive && (ids2.Contains(b.TargetId) || (b.ProductId != null && ids2.Contains(b.ProductId.Value))))
            .Select(b => new { Id = b.ProductId ?? b.TargetId, b.Code }).ToListAsync(ct)).ToLookup(x => x.Id, x => x.Code);
        var pictured = (await db.ProductImages.AsNoTracking().Where(x => ids2.Contains(x.ProductId)).Select(x => x.ProductId).ToListAsync(ct)).ToHashSet();

        return products.Select(p =>
        {
            var rows = Project(p, units[p.Id].ToList(), master, prices);
            var baseRow = rows.FirstOrDefault(r => r.IsBase);
            return new ProductListItem(p.Id, p.Sku, p.Name, p.NameUr, p.Type, p.CategoryId, p.CategoryId is { } c ? paths.GetValueOrDefault(c) : null,
                p.FamilyId, p.FamilyId is { } f ? families.GetValueOrDefault(f) : null, p.BaseUnitId, master.TryGetValue(p.BaseUnitId, out var b) ? b.Code : "",
                p.WeightPerPieceG, string.Join(" · ", rows.Where(r => r.IsActive).Select(r => r.Code)), baseRow?.Retail, p.IsActive,
                productBranches[p.Id].Select(x => x.BranchId).ToList(), variantCounts.GetValueOrDefault(p.Id), p.Brand, p.PreferredVendorId,
                p.PreferredVendorId is { } v ? vendors.GetValueOrDefault(v) : null, p.IsBatchTracked, p.ScanRequired, codes[p.Id].ToList(), pictured.Contains(p.Id));
        }).ToList();
    }

    public async Task<ProductDetail> GetAsync(Guid id, CancellationToken ct = default) => await FindAsync(id, visibleOnly: true, ct) ?? throw NotFound();

    /// <summary>
    /// A product as <see cref="GetAsync"/> shows it, or null. <paramref name="visibleOnly"/> false reads it whatever the caller's branches,
    /// for a BOM that uses another branch's material.
    /// </summary>
    internal async Task<ProductDetail?> FindAsync(Guid id, bool visibleOnly, CancellationToken ct = default)
    {
        var p = await (visibleOnly ? await VisibleAsync(ct) : db.Products.AsNoTracking()).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null) return null;
        var master = await db.MeasureUnits.AsNoTracking().ToDictionaryAsync(u => u.Id, ct);
        var rows = await db.ProductUnits.AsNoTracking().Where(u => u.ProductId == id).ToListAsync(ct);
        var rowIds = rows.Select(r => r.Id).ToList();
        var prices = (await db.ProductUnitPrices.AsNoTracking().Where(x => rowIds.Contains(x.ProductUnitId)).ToListAsync(ct)).ToLookup(x => x.ProductUnitId);
        var attributes = await db.ProductAttributes.AsNoTracking().Where(a => a.ProductId == id).OrderBy(a => a.SortOrder)
            .Select(a => new ProductAttributeItem(a.Name, a.Value)).ToListAsync(ct);
        var branchIds = await db.ProductBranches.AsNoTracking().Where(b => b.ProductId == id).Select(b => b.BranchId).ToListAsync(ct);
        var categoryPath = p.CategoryId is { } cid ? (await catalog.ListCategoriesAsync(ct)).FirstOrDefault(c => c.Id == cid)?.Path : null;
        var familyName = p.FamilyId is { } fid ? await db.ProductFamilies.Where(f => f.Id == fid).Select(f => f.Name).FirstOrDefaultAsync(ct) : null;
        var baseUnit = master[p.BaseUnitId];
        var vendorName = p.PreferredVendorId is { } vid ? await db.Parties.Where(x => x.Id == vid).Select(x => x.Name).FirstOrDefaultAsync(ct) : null;
        var hasImage = await db.ProductImages.AnyAsync(x => x.ProductId == id, ct);
        var variants = await db.ProductVariants.AsNoTracking().Where(v => v.ProductId == id)
            .OrderByDescending(v => v.IsDefault).ThenBy(v => v.SortOrder).ThenBy(v => v.Sku).ToListAsync(ct);
        var variantIds = variants.Select(v => v.Id).ToList();
        var values = (await (from vv in db.ProductVariantValues.AsNoTracking()
                             join a in db.VariantAttributes on vv.AttributeId equals a.Id
                             join x in db.VariantAttributeValues on vv.ValueId equals x.Id
                             where variantIds.Contains(vv.VariantId)
                             orderby a.SortOrder, a.Name
                             select new { vv.VariantId, Ref = new VariantValueRef(a.Id, a.Name, x.Id, x.Value) }).ToListAsync(ct))
            .ToLookup(x => x.VariantId, x => x.Ref);
        var used = (await UsedVariantsAsync(variantIds, ct)).ToHashSet();
        var variantItems = variants.Select(v =>
        {
            var refs = values[v.Id].ToList();
            return new ProductVariantItem(v.Id, v.Sku, v.IsDefault, v.IsActive, refs, refs.Count > 0 ? string.Join(" · ", refs.Select(r => r.Value)) : null,
                v.WeightPerPieceG, v.CostRate, v.RetailPrice, v.WholesalePrice, v.DealerPrice, used.Contains(v.Id));
        }).ToList();
        return new ProductDetail(p.Id, p.Sku, p.Name, p.NameUr, p.Type, p.CategoryId, categoryPath, p.FamilyId, familyName, p.BaseUnitId, baseUnit.Code,
            baseUnit.Group, p.WeightPerPieceG, p.IsBatchTracked, p.ReorderLevel, p.CostRate, p.Notes, p.IsActive, attributes, branchIds, Project(p, rows, master, prices),
            variantItems, p.TaxPercent, p.Brand, p.HsCode, p.MinimumLevel, p.PreferredVendorId, vendorName, p.ScanRequired, p.ExternalQr, hasImage,
            p.MultiVendorBatch, p.MeasureCombinationId, p.TaxCategory, p.LevelUnitCode);
    }

    /// <summary>
    /// The shared conversion (module 05 step 3) for purchase, sale, return and production lines: a quantity in one of the
    /// product's units, in its base unit, with the factor the line must copy and the rate per typed unit on each price list.
    /// </summary>
    /// <remarks>
    /// With a variant: a unit converted by weight uses the variant's own weight per piece, and the variant's own base-unit
    /// price (when set) × the factor replaces the product's price on that list.
    /// </remarks>
    public async Task<Conversion> ConvertToBaseAsync(Guid productId, Guid productUnitId, decimal qty, Guid? variantId = null, CancellationToken ct = default)
    {
        var product = await GetAsync(productId, ct);
        var row = product.Units.FirstOrDefault(u => u.Id == productUnitId && u.IsActive)
                  ?? throw ProblemException.NotFound(ProductErrors.ProductUnitNotFound, "This unit is not one of the product's units.");
        var variant = variantId is null ? null : VariantOf(product, variantId);
        var baseRow = product.Units.First(u => u.IsBase);
        var factor = FactorFor(product, row, variant);
        var baseQty = Math.Round(qty * factor, BaseQtyDecimals, MidpointRounding.AwayFromZero);
        var text = row.IsBase ? $"{Qty(qty)} {row.Code}" : $"{Qty(qty)} {row.Code} ({Qty(baseQty)} {product.BaseUnitCode})";
        decimal? RateOn(decimal? own, decimal? basePrice, decimal? variantPrice) =>
            variantPrice is { } vp ? Math.Round(vp * factor, 4, MidpointRounding.AwayFromZero)
            : factor == row.FactorToBase ? Rate(own, basePrice, factor) : Rate(null, basePrice, factor);
        return new Conversion(productId, row.Id, row.Code, qty, factor, baseQty, product.BaseUnitCode, text, row.AllowLineOverride,
            RateOn(row.Retail, baseRow.Retail, variant?.RetailPrice), RateOn(row.Wholesale, baseRow.Wholesale, variant?.WholesalePrice),
            RateOn(row.Dealer, baseRow.Dealer, variant?.DealerPrice));
    }

    /// <summary>
    /// The variant a line takes: the one chosen (an active variant of the product, or its default variant to move old stock),
    /// else the default variant. A product with active colours or sizes needs a choice.
    /// </summary>
    public static ProductVariantItem VariantOf(ProductDetail product, Guid? variantId)
    {
        if (variantId is { } chosen)
            return product.Variants.FirstOrDefault(v => v.Id == chosen && (v.IsActive || v.IsDefault))
                   ?? throw ProblemException.BadRequest(ProductErrors.VariantNotFound, $"{product.Name}: choose one of its variants.");
        if (product.Variants.Any(v => !v.IsDefault && v.IsActive))
            throw ProblemException.BadRequest(ProductErrors.VariantRequired, $"{product.Name} has colours or sizes: choose which one.");
        return product.Variants.First(v => v.IsDefault);
    }

    /// <summary>A unit's factor to the base unit for a variant: a unit converted by weight uses the variant's own weight per piece.</summary>
    public static decimal FactorFor(ProductDetail product, ProductUnitItem unit, ProductVariantItem? variant)
    {
        if (!unit.ByWeight || variant?.WeightPerPieceG is not { } vw || product.WeightPerPieceG is not { } pw || vw == pw) return unit.FactorToBase;
        return Math.Round(product.BaseGroup == UnitGroup.Weight ? unit.FactorToBase * vw / pw : unit.FactorToBase * pw / vw, 10);
    }

    /// <summary>The product and variant an exact SKU points at, among the products the caller may see; switched-off ones are not found.</summary>
    public async Task<ProductLookup> LookupAsync(string code, CancellationToken ct = default)
    {
        var sku = code?.Trim() ?? "";
        if (sku.Length is 0 or > 40) throw LookupMiss(sku);
        var hit = await (from v in db.ProductVariants.AsNoTracking()
                         join p in await VisibleAsync(ct) on v.ProductId equals p.Id
                         where v.Sku == sku && p.IsActive && (v.IsActive || v.IsDefault)
                         select new { v.Id, v.ProductId, p.Name, v.Sku, v.IsDefault }).FirstOrDefaultAsync(ct) ?? throw LookupMiss(sku);
        var label = (await db.VariantLabelsAsync([hit.Id], ct))[hit.Id];
        return new ProductLookup(hit.ProductId, hit.Name, hit.Id, hit.Sku, label.Name, hit.IsDefault);
    }

    private static ProblemException LookupMiss(string code) =>
        ProblemException.NotFound(ProductErrors.ProductNotFound, $"No product or variant has the code {code}.");

    /// <summary>Variants that stock or a document points at (they keep their values; switch them off instead of removing them).</summary>
    internal async Task<IReadOnlyList<Guid>> UsedVariantsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var used = await db.StockLedger.Where(l => ids.Contains(l.VariantId)).Select(l => l.VariantId).Distinct().ToListAsync(ct);
        used.AddRange(await db.StockDocumentLines.Where(l => ids.Contains(l.VariantId)).Select(l => l.VariantId).Distinct().ToListAsync(ct));
        used.AddRange(await db.PurchaseLines.Where(l => ids.Contains(l.VariantId)).Select(l => l.VariantId).Distinct().ToListAsync(ct));
        used.AddRange(await db.PurchaseOrderLines.Where(l => ids.Contains(l.VariantId)).Select(l => l.VariantId).Distinct().ToListAsync(ct));
        used.AddRange(await db.SaleLines.Where(l => ids.Contains(l.VariantId)).Select(l => l.VariantId).Distinct().ToListAsync(ct));
        return used.Distinct().ToList();
    }

    /// <summary>A unit's own price, else the base unit's price × factor (module 05).</summary>
    private static decimal? Rate(decimal? own, decimal? basePrice, decimal factor) =>
        own ?? (basePrice is { } b ? Math.Round(b * factor, 4, MidpointRounding.AwayFromZero) : null);

    // ------------------------------------------------------------------ write

    public Task<Guid> CreateAsync(SaveProductCommand command, CancellationToken ct = default) => CreateAsync(command, writeAudit: true, ct);

    /// <summary>The import writes one audit entry for the whole file instead of one per product.</summary>
    internal Task<Guid> CreateAsync(SaveProductCommand command, bool writeAudit, CancellationToken ct) => db.InTransactionAsync(async () =>
    {
        var product = new Product { Id = Uuid.New(), CreatedAt = clock.UtcNow, CreatedByUserId = ActorId };
        if (string.IsNullOrWhiteSpace(command.Sku))
        {
            var branchId = await branches.ResolveForWriteAsync(null, ct);
            command = command with { Sku = (await series.NextAsync(DocumentTypes.ProductCode, branchId, DateOnly.FromDateTime(clock.UtcNow.UtcDateTime), ct)).Text };
        }
        var plan = await PlanAsync(product, command, ct);
        db.Products.Add(product);
        await db.SaveChangesAsync(ct);
        await SaveChildrenAsync(product, plan, ct);
        if (writeAudit)
            await audit.WriteAsync(new AuditEntry(AuditActions.ProductCreated, TenantId, ActorId, "Product", product.Id, Snapshot(product, plan)), ct);
        return product.Id;
    }, ct);

    /// <summary>Runs every check of a new product without saving anything (the import's preview).</summary>
    internal async Task ValidateNewAsync(SaveProductCommand command, CancellationToken ct) =>
        await PlanAsync(new Product { Id = Guid.Empty }, command, ct);

    public Task UpdateAsync(Guid id, SaveProductCommand command, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var product = await (await VisibleAsync(ct, tracked: true)).FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw NotFound();
        var before = await GetAsync(id, ct);
        await CheckLockedAsync(product, command, ct);
        var plan = await PlanAsync(product, command, ct);
        product.UpdatedAt = clock.UtcNow;
        await SaveChildrenAsync(product, plan, ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.ProductUpdated, TenantId, ActorId, "Product", id,
            new { before = new { before.Sku, before.Name, before.Type, before.BaseUnitCode, before.WeightPerPieceG, Units = before.Units.Select(u => u.Definition) },
                  after = Snapshot(product, plan) }), ct);
    }, ct);

    /// <summary>A product with stock movements or on a stock document cannot be deleted (switch it off); later modules add their documents here.</summary>
    public Task DeleteAsync(Guid id, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var product = await (await VisibleAsync(ct, tracked: true)).FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw NotFound();
        if (await UsedInBomOfAsync(id, ct) is { } user)
            throw new ProblemException(409, ProductErrors.ProductInUse, $"This product is a material of {user}'s bill of materials; take it out there first.");
        if (await db.StockLedger.AnyAsync(l => l.ProductId == id, ct) || await db.StockDocumentLines.AnyAsync(l => l.ProductId == id, ct)
            || await db.PurchaseLines.AnyAsync(l => l.ProductId == id, ct) || await db.SaleLines.AnyAsync(l => l.ProductId == id, ct)
            || await db.PurchaseOrderLines.AnyAsync(l => l.ProductId == id, ct))
            throw new ProblemException(409, ProductErrors.ProductInUse, "This product has stock movements. Switch it off instead of deleting it.");
        db.Products.Remove(product);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.ProductDeleted, TenantId, ActorId, "Product", id, new { product.Sku, product.Name }), ct);
    }, ct);

    // ------------------------------------------------------------------ rules

    private sealed record PlannedUnit(
        ProductUnitKind Kind, Guid? UnitId, string? PackName, UnitGroup Group, decimal? DefQty, string? DefRef, string? DefText, decimal? GroupFactor,
        bool IsOverride, bool AllowLineOverride, bool IsActive, bool IsPurchaseDefault, bool IsSaleDefault, decimal? Retail, decimal? Wholesale, decimal? Dealer);

    private sealed record Plan(IReadOnlyList<ProductAttributeItem> Attributes, IReadOnlyList<Guid> BranchIds, IReadOnlyList<PlannedUnit> Units);

    /// <summary>The fields the Form Designer made required on the item master, checked here as well as on the screen.</summary>
    private async Task CheckRequiredAsync(SaveProductCommand c, Guid? categoryId, CancellationToken ct)
    {
        var required = await formDesign.RequiredAsync(ProductFormKey, ct);
        if (required.Count == 0) return;
        var filled = new Dictionary<string, (bool Has, string Label)>
        {
            ["nameUr"] = (!string.IsNullOrWhiteSpace(c.NameUr), "Name in Urdu"),
            ["brand"] = (!string.IsNullOrWhiteSpace(c.Brand), "Brand"),
            ["familyId"] = (c.FamilyId is not null, "Family"),
            ["categoryId"] = (categoryId is not null, "Department"),
            ["hsCode"] = (!string.IsNullOrWhiteSpace(c.HsCode), "H.S. code"),
            ["costRate"] = (c.CostRate is not null, "Cost rate"),
            ["minimumLevel"] = (c.MinimumLevel is not null, "Minimum level"),
            ["reorderLevel"] = (c.ReorderLevel is not null, "Reorder level"),
            ["weightPerPieceG"] = (c.WeightPerPieceG is not null, "Weight per piece"),
            ["preferredVendorId"] = (c.PreferredVendorId is not null, "Preferred vendor"),
            ["externalQr"] = (!string.IsNullOrWhiteSpace(c.ExternalQr), "External QR"),
            ["notes"] = (!string.IsNullOrWhiteSpace(c.Notes), "Notes"),
        };
        var missing = required.Where(r => filled.TryGetValue(r.Key, out var f) && !f.Has).Select(r => r.Value ?? filled[r.Key].Label).ToList();
        if (missing.Count > 0) throw Invalid($"Enter {string.Join(", ", missing)}.");
    }

    /// <summary>Form designer "lock after save": a saved product keeps the value of a locked field.</summary>
    private async Task CheckLockedAsync(Product p, SaveProductCommand c, CancellationToken ct)
    {
        var locked = await formDesign.LockedAsync(ProductFormKey, ct);
        if (locked.Count == 0) return;
        static string? S(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
        static bool Same(decimal? a, decimal? b) => a is null ? b is null : b is not null && Math.Abs(a.Value - b.Value) < 0.0001m;
        var same = new Dictionary<string, (bool Same, string Label)>
        {
            ["name"] = (S(c.Name) == p.Name, "Name"),
            ["nameUr"] = (S(c.NameUr) == S(p.NameUr), "Name in Urdu"),
            ["brand"] = (S(c.Brand) == S(p.Brand), "Brand"),
            ["familyId"] = (c.FamilyId == p.FamilyId, "Family"),
            ["categoryId"] = (c.FamilyId is not null || c.CategoryId == p.CategoryId, "Department"),   // a family brings its own
            ["hsCode"] = (S(c.HsCode) == S(p.HsCode), "H.S. code"),
            ["costRate"] = (Same(c.CostRate, p.CostRate), "Cost rate"),
            ["minimumLevel"] = (Same(c.MinimumLevel, p.MinimumLevel), "Minimum level"),
            ["reorderLevel"] = (Same(c.ReorderLevel, p.ReorderLevel), "Reorder level"),
            ["weightPerPieceG"] = (Same(c.WeightPerPieceG, p.WeightPerPieceG), "Weight per piece"),
            ["externalQr"] = (S(c.ExternalQr) == S(p.ExternalQr), "External QR"),
            ["notes"] = (S(c.Notes) == S(p.Notes), "Notes"),
        };
        var changed = locked.Where(l => same.TryGetValue(l.Key, out var f) && !f.Same).Select(l => l.Value ?? same[l.Key].Label).ToList();
        if (changed.Count > 0) throw Invalid($"{string.Join(", ", changed)} cannot change after the product is saved (locked in the form designer).");
    }

    /// <summary>Checks the command and applies the product's own fields; returns the attribute, branch and unit rows to save.</summary>
    private async Task<Plan> PlanAsync(Product product, SaveProductCommand c, CancellationToken ct)
    {
        var sku = c.Sku.Trim();
        var name = c.Name.Trim();
        if (sku.Length == 0 || name.Length == 0) throw Invalid("Enter the SKU and the product name.");
        if (sku.Length > 40) throw Invalid("The SKU is at most 40 characters.");
        if (name.Length > 200 || c.NameUr?.Trim().Length > 200) throw Invalid("A product name is at most 200 characters.");
        if (c.Notes?.Trim().Length > 1000) throw Invalid("Notes are at most 1000 characters.");
        if (!Enum.IsDefined(c.Type)) throw Invalid("Choose the product type.");
        if (await db.Products.AnyAsync(p => p.Id != product.Id && p.Sku == sku, ct)
            || await db.ProductVariants.AnyAsync(v => v.Sku == sku && !(v.ProductId == product.Id && v.IsDefault), ct))
            throw new ProblemException(409, ProductErrors.ProductSkuTaken, "A product or variant with this SKU already exists.");
        if (await db.Products.AnyAsync(p => p.Id != product.Id && p.Name == name, ct))
            throw new ProblemException(409, ProductErrors.ProductNameTaken, "A product with this name already exists.");

        var categoryId = c.CategoryId;
        if (c.FamilyId is { } familyId)
        {
            var family = await db.ProductFamilies.AsNoTracking().FirstOrDefaultAsync(f => f.Id == familyId, ct) ?? throw Invalid("Choose a family of this company.");
            categoryId = family.CategoryId ?? categoryId;   // the family's category is its products' category
        }
        if (categoryId is { } cid && !await db.ProductCategories.AnyAsync(x => x.Id == cid, ct)) throw Invalid("Choose a category of this company.");
        await CheckRequiredAsync(c, categoryId, ct);
        if (c.WeightPerPieceG is <= 0) throw Invalid("The weight per piece must be above 0 grams (or left empty).");
        if (c.ReorderLevel is < 0) throw Invalid("The reorder level cannot be below 0.");
        if (c.CostRate is < 0) throw Invalid("The cost rate cannot be below 0.");
        if (!Enum.IsDefined(c.TaxCategory)) throw Invalid("Choose the tax category.");
        if (c.LevelUnitCode?.Trim().Length > 40) throw Invalid("Choose the levels' unit from the product's units.");
        if (c.TaxPercent is < 0 or > 100) throw Invalid("The tax % must be between 0 and 100 (or left empty for the company's rate).");
        if (c.MinimumLevel is < 0) throw Invalid("The minimum level cannot be below 0.");
        if (c.MinimumLevel is { } min && c.ReorderLevel is { } reorder && min > reorder) throw Invalid("The minimum level cannot be above the reorder level.");
        if (c.Brand?.Trim().Length > 80 || c.HsCode?.Trim().Length > 20 || c.ExternalQr?.Trim().Length > 500)
            throw Invalid("Brand is at most 80 characters, the H.S. code 20 and the external QR 500.");
        if (c.PreferredVendorId is { } vid && vid != product.PreferredVendorId
            && !await db.Parties.AnyAsync(x => x.Id == vid && x.IsActive && (x.Roles & PartyRoles.Vendor) != 0, ct))
            throw Invalid("Choose an active vendor of this company as the preferred vendor.");
        if (!IsMade(c.Type) && await db.ProductBoms.AnyAsync(b => b.ProductId == product.Id, ct))
            throw Invalid("This product has a bill of materials, so it stays semi-finished or finished. Delete its BOM versions first.");

        var master = await db.MeasureUnits.AsNoTracking().ToDictionaryAsync(u => u.Id, ct);
        if (!master.TryGetValue(c.BaseUnitId, out var baseUnit) || (!baseUnit.IsActive && product.BaseUnitId != c.BaseUnitId))
            throw Invalid("Choose the base (stock) unit from the units of measure.");
        // Stock is kept in the base unit and valued in the type's stock account: both are fixed once stock moved.
        if ((product.BaseUnitId != c.BaseUnitId && product.BaseUnitId != Guid.Empty || product.Type != c.Type && product.Type != 0)
            && await db.StockLedger.AnyAsync(l => l.ProductId == product.Id, ct))
            throw Invalid("This product has stock movements, so its base unit and type cannot change.");

        var attributes = new List<ProductAttributeItem>();
        foreach (var a in c.Attributes ?? [])
        {
            var (an, av) = (a.Name?.Trim() ?? "", a.Value?.Trim() ?? "");
            if (an.Length == 0 && av.Length == 0) continue;
            if (an.Length == 0 || av.Length == 0) throw Invalid("Every attribute needs a name and a value (Size = 1/2\").");
            if (attributes.Any(x => string.Equals(x.Name, an, StringComparison.OrdinalIgnoreCase))) throw Invalid($"The attribute {an} is listed twice.");
            attributes.Add(new ProductAttributeItem(an, av));
        }

        var branchIds = (c.BranchIds ?? []).Distinct().ToList();
        foreach (var b in branchIds) await branches.EnsureAllowedAsync(b, ct);

        var units = PlanUnits(c, master, baseUnit);
        // The template it was set up from: any of the company's, or the one it already had (even if switched off since).
        if (c.MeasureCombinationId is { } mc && mc != product.MeasureCombinationId && !await db.MeasureCombinations.AnyAsync(x => x.Id == mc && x.IsActive, ct))
            throw Invalid("Choose the measurement from the Measurement Designer's active combinations.");
        product.MeasureCombinationId = c.MeasureCombinationId;

        (product.Sku, product.Name, product.NameUr, product.Type) = (sku, name, string.IsNullOrWhiteSpace(c.NameUr) ? null : c.NameUr.Trim(), c.Type);
        (product.CategoryId, product.FamilyId, product.BaseUnitId, product.WeightPerPieceG) = (categoryId, c.FamilyId, c.BaseUnitId, c.WeightPerPieceG);
        (product.IsBatchTracked, product.ReorderLevel, product.CostRate, product.IsActive) = (c.IsBatchTracked, c.ReorderLevel, c.CostRate, c.IsActive);
        product.Notes = string.IsNullOrWhiteSpace(c.Notes) ? null : c.Notes.Trim();
        product.TaxCategory = c.TaxCategory;
        product.LevelUnitCode = string.IsNullOrWhiteSpace(c.LevelUnitCode) ? null : c.LevelUnitCode.Trim();
        // Zero-rated and exempt charge no tax: their rate is 0, so every document's tax follows without knowing the category.
        product.TaxPercent = c.TaxCategory != TaxCategory.Standard ? 0 : c.TaxPercent is { } tp ? Math.Round(tp, 4) : null;
        (product.Brand, product.HsCode, product.ExternalQr) = (Clean(c.Brand), Clean(c.HsCode), Clean(c.ExternalQr));
        // Multi-vendor batch (eas-accounts vendor mode): each vendor's lot is its own batch, so batches and scanning are on.
        product.MultiVendorBatch = c.MultiVendorBatch;
        (product.MinimumLevel, product.PreferredVendorId) = (c.MinimumLevel, c.PreferredVendorId);
        (product.IsBatchTracked, product.ScanRequired) = (c.IsBatchTracked || c.MultiVendorBatch, c.ScanRequired || c.MultiVendorBatch);
        return new Plan(attributes, branchIds, units);
    }

    private static List<PlannedUnit> PlanUnits(SaveProductCommand c, IReadOnlyDictionary<Guid, MeasureUnit> master, MeasureUnit baseUnit)
    {
        var input = (c.Units ?? []).ToList();
        if (!input.Any(u => u.Kind == ProductUnitKind.Standard && u.UnitId == baseUnit.Id))
            input.Insert(0, new SaveProductUnit(ProductUnitKind.Standard, baseUnit.Id, null, null, null, false, true, false, false, null, null, null));
        if (input.Any(u => !Enum.IsDefined(u.Kind))) throw UnitInvalid("A unit row is a standard unit or a packing.");
        // One dual measurement (than + gaz: each line types the than's length): two would leave a line's size ambiguous.
        if (input.Count(u => u.Kind == ProductUnitKind.Pack && u.AllowLineOverride && u.IsActive) > 1)
            throw UnitInvalid("A product has at most one dual packing (than + gaz). Untick Dual on the others.");
        if (input.Any(u => u.Retail is < 0 || u.Wholesale is < 0 || u.Dealer is < 0)) throw UnitInvalid("Prices cannot be below 0.");

        var wpp = c.WeightPerPieceG;
        var planned = new List<PlannedUnit>();
        var factorOf = new Dictionary<Guid, decimal>();   // the product's own factor of each standard unit, for packings defined by it

        // Standard units first: of the master, once each, convertible to the base unit.
        foreach (var u in input.Where(u => u.Kind == ProductUnitKind.Standard))
        {
            if (u.UnitId is not { } uid || !master.TryGetValue(uid, out var unit)) throw UnitInvalid("Choose each standard unit from the units of measure.");
            if (factorOf.ContainsKey(uid)) throw UnitInvalid($"{unit.Code} is listed twice.");
            var isBase = uid == baseUnit.Id;
            if (!isBase && FactorToBase(unit.Group, unit.GroupFactor, baseUnit, wpp) is null)
                throw UnitInvalid(wpp is null && Mixes(unit.Group, baseUnit.Group)
                    ? $"{unit.Code} is a {unit.Group.ToString().ToLowerInvariant()} unit and this product is kept in {baseUnit.Code}. Enter the weight per piece to use both."
                    : $"{unit.Code} cannot be converted to {baseUnit.Code}.");

            decimal? gf = null, defQty = null;
            string? defRef = null, defText = null;
            if (!isBase && u.DefQty is { } q && !string.IsNullOrWhiteSpace(u.DefRef))
            {
                if (q <= 0) throw UnitInvalid("Quantities in the definitions must be above 0.");
                if (RefUnit(u.DefRef, master) is not { } by || by.Group != unit.Group || by.Id == uid)
                    throw UnitInvalid($"{unit.Code}: an override is defined by another unit of the same group.");
                var factor = Math.Round(q * by.GroupFactor, 10);
                if (factor != unit.GroupFactor)   // an override equal to the master factor is no override
                {
                    if (!unit.AllowItemOverride)
                        throw UnitInvalid($"{unit.Code} is a fixed unit; it cannot be changed per product (unlock it in Units of measure).");
                    (gf, defQty, defRef, defText) = (factor, q, $"U:{by.Id}", $"1 {unit.Code} = {Qty(q)} {by.Code}");
                }
            }
            factorOf[uid] = gf ?? unit.GroupFactor;
            planned.Add(new PlannedUnit(ProductUnitKind.Standard, uid, null, unit.Group, defQty, defRef, defText, gf, gf is not null, false,
                isBase || u.IsActive, u.IsPurchaseDefault, u.IsSaleDefault, u.Retail, u.Wholesale, u.Dealer));
        }

        // Packings in list order: each defined by a unit or a packing listed above it.
        var packs = new Dictionary<string, (UnitGroup Group, decimal Factor, string Name)>(StringComparer.OrdinalIgnoreCase);
        foreach (var u in input.Where(u => u.Kind == ProductUnitKind.Pack))
        {
            var packName = u.PackName?.Trim() ?? "";
            if (packName.Length == 0 || u.DefQty is not { } q || string.IsNullOrWhiteSpace(u.DefRef))
                throw UnitInvalid("Every packing needs a name and \"1 pack = how many of which unit\".");
            if (packName.Length > 60) throw UnitInvalid("A packing name is at most 60 characters.");
            if (packs.ContainsKey(packName)) throw UnitInvalid($"The packing {packName} is listed twice.");
            if (master.Values.Any(m => string.Equals(m.Code, packName, StringComparison.OrdinalIgnoreCase) || string.Equals(m.Name, packName, StringComparison.OrdinalIgnoreCase)))
                throw UnitInvalid($"{packName} is a unit of measure; give the packing another name.");
            if (q <= 0) throw UnitInvalid("Quantities in the definitions must be above 0.");

            (UnitGroup Group, decimal Factor, string Name)? by = null;
            string? defRef = null;
            if (RefUnit(u.DefRef, master) is { } ru)
                (by, defRef) = ((ru.Group, factorOf.GetValueOrDefault(ru.Id, ru.GroupFactor), ru.Code), $"U:{ru.Id}");
            else if (u.DefRef!.StartsWith("P:", StringComparison.Ordinal) && packs.TryGetValue(u.DefRef[2..].Trim(), out var rp))
                (by, defRef) = (rp, $"P:{rp.Name}");
            if (by is not { } r) throw UnitInvalid($"Packing {packName}: define it by a unit or a packing listed above it.");

            var factor = Math.Round(q * r.Factor, 10);
            if (FactorToBase(r.Group, factor, baseUnit, wpp) is null)
                throw UnitInvalid($"Packing {packName}: {r.Name} cannot be converted to {baseUnit.Code}" + (wpp is null && Mixes(r.Group, baseUnit.Group) ? " without the weight per piece." : "."));
            packs[packName] = (r.Group, factor, packName);
            planned.Add(new PlannedUnit(ProductUnitKind.Pack, null, packName, r.Group, q, defRef, $"1 {packName} = {Qty(q)} {r.Name}", factor, false,
                u.AllowLineOverride, u.IsActive, u.IsPurchaseDefault, u.IsSaleDefault, u.Retail, u.Wholesale, u.Dealer));
        }

        // Defaults: one each, an active unit; none = the base unit.
        if (planned.Count(p => p.IsPurchaseDefault) > 1 || planned.Count(p => p.IsSaleDefault) > 1)
            throw UnitInvalid("Choose one default purchase unit and one default sale unit.");
        if (planned.Any(p => (p.IsPurchaseDefault || p.IsSaleDefault) && !p.IsActive)) throw UnitInvalid("A default unit must be active.");
        var baseIndex = planned.FindIndex(p => p.UnitId == baseUnit.Id);
        if (!planned.Any(p => p.IsPurchaseDefault)) planned[baseIndex] = planned[baseIndex] with { IsPurchaseDefault = true };
        if (!planned.Any(p => p.IsSaleDefault)) planned[baseIndex] = planned[baseIndex] with { IsSaleDefault = true };
        return planned;
    }

    private async Task SaveChildrenAsync(Product product, Plan plan, CancellationToken ct)
    {
        // Every product has its default variant, carrying the product's SKU (module 06, variants under one product).
        var variant = await db.ProductVariants.FirstOrDefaultAsync(v => v.ProductId == product.Id && v.IsDefault, ct);
        if (variant is null)
            db.ProductVariants.Add(new ProductVariant { Id = Uuid.New(), ProductId = product.Id, Sku = product.Sku, IsDefault = true, CreatedAt = clock.UtcNow });
        else
            variant.Sku = product.Sku;

        // Attributes and branches: replaced.
        await db.ProductAttributes.Where(a => a.ProductId == product.Id).ExecuteDeleteAsync(ct);
        await db.ProductBranches.Where(b => b.ProductId == product.Id).ExecuteDeleteAsync(ct);
        db.ProductAttributes.AddRange(plan.Attributes.Select((a, i) => new ProductAttribute { ProductId = product.Id, Name = a.Name, Value = a.Value, SortOrder = i }));
        db.ProductBranches.AddRange(plan.BranchIds.Select(b => new ProductBranch { ProductId = product.Id, BranchId = b }));

        // Units: matched by unit (standard) or name (packing) so a unit keeps its id; the rest removed.
        // Documents (modules 07–10) will switch a used unit off instead of removing it.
        var existing = await db.ProductUnits.Where(u => u.ProductId == product.Id).ToListAsync(ct);
        var existingIds = existing.Select(u => u.Id).ToList();
        var prices = await db.ProductUnitPrices.Where(x => existingIds.Contains(x.ProductUnitId)).ToListAsync(ct);
        var kept = new HashSet<Guid>();
        for (var i = 0; i < plan.Units.Count; i++)
        {
            var p = plan.Units[i];
            var row = existing.FirstOrDefault(e => !kept.Contains(e.Id) && e.Kind == p.Kind &&
                (p.Kind == ProductUnitKind.Standard ? e.UnitId == p.UnitId : string.Equals(e.PackName, p.PackName, StringComparison.OrdinalIgnoreCase)));
            if (row is null)
            {
                row = new ProductUnit { Id = Uuid.New(), ProductId = product.Id, Kind = p.Kind };
                db.ProductUnits.Add(row);
            }
            kept.Add(row.Id);
            (row.UnitId, row.PackName, row.Group, row.DefQty, row.DefRef, row.DefText) = (p.UnitId, p.PackName, p.Group, p.DefQty, p.DefRef, p.DefText);
            (row.GroupFactor, row.IsOverride, row.AllowLineOverride, row.IsActive) = (p.GroupFactor, p.IsOverride, p.AllowLineOverride, p.IsActive);
            (row.IsPurchaseDefault, row.IsSaleDefault, row.SortOrder) = (p.IsPurchaseDefault, p.IsSaleDefault, i);
            SetPrice(row.Id, PriceList.Retail, p.Retail);
            SetPrice(row.Id, PriceList.Wholesale, p.Wholesale);
            SetPrice(row.Id, PriceList.Dealer, p.Dealer);
        }
        var removed = existing.Where(e => !kept.Contains(e.Id)).ToList();
        var removedIds = removed.Select(e => e.Id).ToList();
        if (removedIds.Count > 0 && (await db.StockDocumentLines.AnyAsync(l => removedIds.Contains(l.ProductUnitId), ct)
                || await db.PurchaseLines.AnyAsync(l => removedIds.Contains(l.ProductUnitId), ct)
                || await db.PurchaseOrderLines.AnyAsync(l => removedIds.Contains(l.ProductUnitId), ct)
                || await db.SaleLines.AnyAsync(l => removedIds.Contains(l.ProductUnitId), ct)))
            throw new ProblemException(409, ProductErrors.ProductUnitInUse, "A removed unit is used on stock documents, purchases or sales; keep it (switch it off) instead.");
        if (removedIds.Count > 0 && await db.ProductBomLines.Where(l => removedIds.Contains(l.ProductUnitId))
                .Join(db.ProductBoms, l => l.BomId, b => b.Id, (l, b) => new { l.ProductUnitId, b.ProductId })
                .Join(db.Products, x => x.ProductId, p => p.Id, (x, p) => new { x.ProductUnitId, p.Name }).FirstOrDefaultAsync(ct) is { } used)
        {
            var row = removed.First(e => e.Id == used.ProductUnitId);
            var code = row.PackName ?? await db.MeasureUnits.Where(m => m.Id == row.UnitId).Select(m => m.Code).FirstOrDefaultAsync(ct);
            throw new ProblemException(409, ProductErrors.ProductUnitInUse,
                $"{code} is used in {used.Name}'s bill of materials; keep it (switch it off) or change the BOM first.");
        }
        db.ProductUnitPrices.RemoveRange(prices.Where(x => !kept.Contains(x.ProductUnitId)));
        db.ProductUnits.RemoveRange(removed);
        await db.SaveChangesAsync(ct);

        void SetPrice(Guid rowId, PriceList list, decimal? price)
        {
            var current = prices.FirstOrDefault(x => x.ProductUnitId == rowId && x.PriceList == list);
            if (price is not { } value)
            {
                if (current is not null) db.ProductUnitPrices.Remove(current);
            }
            else if (current is null) db.ProductUnitPrices.Add(new ProductUnitPrice { ProductUnitId = rowId, PriceList = list, Price = value });
            else current.Price = value;
        }
    }

    /// <summary>Semi-finished and finished products are made, so they have a bill of materials.</summary>
    public static bool IsMade(ProductType type) => type is ProductType.SemiFinished or ProductType.Finished;

    /// <summary>The name of a product whose BOM uses this one as a material or its scrap, or null.</summary>
    private Task<string?> UsedInBomOfAsync(Guid id, CancellationToken ct) =>
        db.ProductBomLines.Where(l => l.ComponentId == id || l.ScrapProductId == id)
            .Join(db.ProductBoms, l => l.BomId, b => b.Id, (l, b) => b.ProductId)
            .Join(db.Products, pid => pid, p => p.Id, (pid, p) => p.Name)
            .FirstOrDefaultAsync(ct);

    // ------------------------------------------------------------------ conversion

    /// <summary>
    /// Base units in one of a unit of <paramref name="group"/> holding <paramref name="groupFactor"/> of its group's smallest unit.
    /// Same group: the ratio of the factors. Weight ↔ count: through the weight per piece. Otherwise null (cannot convert).
    /// </summary>
    public static decimal? FactorToBase(UnitGroup group, decimal groupFactor, MeasureUnit baseUnit, decimal? weightPerPieceG)
    {
        decimal? smallest = group == baseUnit.Group ? groupFactor
            : weightPerPieceG is > 0 && group == UnitGroup.Weight && baseUnit.Group == UnitGroup.Count ? groupFactor / weightPerPieceG.Value   // grams → pieces
            : weightPerPieceG is > 0 && group == UnitGroup.Count && baseUnit.Group == UnitGroup.Weight ? groupFactor * weightPerPieceG.Value   // pieces → grams
            : null;
        return smallest is { } s ? Math.Round(s / baseUnit.GroupFactor, 10) : null;
    }

    private static bool Mixes(UnitGroup a, UnitGroup b) =>
        (a == UnitGroup.Weight && b == UnitGroup.Count) || (a == UnitGroup.Count && b == UnitGroup.Weight);

    private static IReadOnlyList<ProductUnitItem> Project(
        Product p, IReadOnlyList<ProductUnit> rows, IReadOnlyDictionary<Guid, MeasureUnit> master, ILookup<Guid, ProductUnitPrice> prices)
    {
        var baseUnit = master[p.BaseUnitId];
        return rows.OrderBy(r => r.SortOrder).Select(r =>
        {
            var unit = r.UnitId is { } uid ? master.GetValueOrDefault(uid) : null;
            var code = r.Kind == ProductUnitKind.Pack ? r.PackName! : unit?.Code ?? "?";
            var gf = r.GroupFactor ?? unit?.GroupFactor ?? 0;
            var factor = FactorToBase(r.Group, gf, baseUnit, p.WeightPerPieceG) ?? 0;
            var isBase = r.Kind == ProductUnitKind.Standard && r.UnitId == p.BaseUnitId;
            var byWeight = r.Group != baseUnit.Group;
            var definition = isBase ? $"1 {code} (base unit)"
                : r.DefText is { } own ? $"{own}" + (own.EndsWith($" {baseUnit.Code}", StringComparison.Ordinal) ? "" : $" = {Qty(factor)} {baseUnit.Code}")
                : $"1 {code} = {Qty(factor)} {baseUnit.Code}";
            if (byWeight && !isBase) definition += " (by weight per piece)";
            decimal? Price(PriceList l) => prices[r.Id].FirstOrDefault(x => x.PriceList == l)?.Price;
            return new ProductUnitItem(r.Id, r.Kind, r.UnitId, code, unit?.Name, r.Group, r.DefQty, r.DefRef, definition, factor, isBase, r.IsOverride, byWeight,
                r.Kind == ProductUnitKind.Pack ? r.AllowLineOverride : unit?.AllowLineOverride ?? false, r.IsPurchaseDefault, r.IsSaleDefault, r.SortOrder,
                r.IsActive, Price(PriceList.Retail), Price(PriceList.Wholesale), Price(PriceList.Dealer));
        }).ToList();
    }

    /// <summary>Products the caller's branches use (or every branch uses).</summary>
    private async Task<IQueryable<Product>> VisibleAsync(CancellationToken ct, bool tracked = false)
    {
        var visible = (await branches.GetAsync(ct)).VisibleIds.ToList();
        var query = tracked ? db.Products : db.Products.AsNoTracking();
        return query.Where(p => !db.ProductBranches.Any(b => b.ProductId == p.Id) || db.ProductBranches.Any(b => b.ProductId == p.Id && visible.Contains(b.BranchId)));
    }

    private static MeasureUnit? RefUnit(string? defRef, IReadOnlyDictionary<Guid, MeasureUnit> master) =>
        defRef is not null && defRef.StartsWith("U:", StringComparison.Ordinal) && Guid.TryParse(defRef[2..], out var id) ? master.GetValueOrDefault(id) : null;

    /// <summary>1000, 0.1215, 26.3157894737: no trailing zeros.</summary>
    public static string Qty(decimal q) => q.ToString("#,0.##########", CultureInfo.InvariantCulture);

    private static object Snapshot(Product p, Plan plan) => new
    {
        p.Sku, p.Name, p.Type, p.CategoryId, p.FamilyId, p.BaseUnitId, p.WeightPerPieceG, p.IsActive,
        Attributes = plan.Attributes, plan.BranchIds, Units = plan.Units.Select(u => u.DefText ?? u.UnitId?.ToString()),
    };

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    // ------------------------------------------------------------------ picture

    public async Task<ProductImageItem?> GetImageAsync(Guid id, CancellationToken ct = default)
    {
        if (!await (await VisibleAsync(ct)).AnyAsync(p => p.Id == id, ct)) throw NotFound();
        var img = await db.ProductImages.AsNoTracking().FirstOrDefaultAsync(x => x.ProductId == id, ct);
        return img is null ? null : new ProductImageItem($"data:{img.ContentType};base64,{Convert.ToBase64String(img.Data)}", img.ContentType, img.UpdatedAt);
    }

    /// <summary>Sets or (with null) removes the product's picture: PNG, JPEG or WebP of at most 512 KB.</summary>
    public Task SaveImageAsync(Guid id, byte[]? data, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        if (!await (await VisibleAsync(ct)).AnyAsync(p => p.Id == id, ct)) throw NotFound();
        string? type = null;
        if (data is not null)
        {
            if (data.Length is 0 or > ProductImage.MaxBytes) throw Invalid("The picture is at most 512 KB.");
            type = EAS.PropertyERP.Modules.Products.Barcodes.CompanyLogoService.Sniff(data) ?? throw Invalid("Use a PNG, JPEG or WebP picture.");
        }
        var img = await db.ProductImages.FirstOrDefaultAsync(x => x.ProductId == id, ct);
        if (data is null) { if (img is not null) db.ProductImages.Remove(img); }
        else if (img is null) db.ProductImages.Add(new ProductImage { ProductId = id, Data = data, ContentType = type!, UpdatedAt = clock.UtcNow });
        else (img.Data, img.ContentType, img.UpdatedAt) = (data, type!, clock.UtcNow);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.ProductUpdated, TenantId, ActorId, "Product", id, new { Picture = data is null ? "removed" : $"{data.Length} bytes" }), ct);
    }, ct);

    private static ProblemException Invalid(string message) => ProblemException.BadRequest(ProductErrors.ProductInvalid, message);
    private static ProblemException UnitInvalid(string message) => ProblemException.BadRequest(ProductErrors.ProductUnitInvalid, message);
    private static ProblemException NotFound() => ProblemException.NotFound(ProductErrors.ProductNotFound, "Product not found.");
}

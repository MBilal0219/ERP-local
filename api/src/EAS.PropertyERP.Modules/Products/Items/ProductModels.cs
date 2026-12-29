using EAS.PropertyERP.Core.Products;

namespace EAS.PropertyERP.Modules.Products.Items;

public sealed record ProductAttributeItem(string Name, string Value);

/// <summary>A row of the product list. RetailPrice: the base unit's retail price. Barcodes: its active codes, so a scan finds the row. HasImage: a picture is saved (GET /api/products/{id}/image).</summary>
public sealed record ProductListItem(
    Guid Id, string Sku, string Name, string? NameUr, ProductType Type, Guid? CategoryId, string? CategoryPath, Guid? FamilyId, string? FamilyName,
    Guid BaseUnitId, string BaseUnitCode, decimal? WeightPerPieceG, string UnitsText, decimal? RetailPrice, bool IsActive, IReadOnlyList<Guid> BranchIds,
    int VariantCount, string? Brand = null, Guid? PreferredVendorId = null, string? PreferredVendorName = null, bool IsBatchTracked = false,
    bool ScanRequired = false, IReadOnlyList<string>? Barcodes = null, bool HasImage = false);

/// <summary>
/// One unit of the product as the grid shows it. Code: the unit's short name or the packing's name.
/// Definition: "1 Gross = 144 Pcs" (the master's or the product's own); FactorToBase: base units in one of this unit.
/// ByWeight: converts through the product's weight per piece. Prices: as set; null = base unit price × factor.
/// </summary>
public sealed record ProductUnitItem(
    Guid Id, ProductUnitKind Kind, Guid? UnitId, string Code, string? UnitName, UnitGroup Group, decimal? DefQty, string? DefRef, string Definition,
    decimal FactorToBase, bool IsBase, bool IsOverride, bool ByWeight, bool AllowLineOverride, bool IsPurchaseDefault, bool IsSaleDefault,
    int SortOrder, bool IsActive, decimal? Retail, decimal? Wholesale, decimal? Dealer);

public sealed record ProductDetail(
    Guid Id, string Sku, string Name, string? NameUr, ProductType Type, Guid? CategoryId, string? CategoryPath, Guid? FamilyId, string? FamilyName,
    Guid BaseUnitId, string BaseUnitCode, UnitGroup BaseGroup, decimal? WeightPerPieceG, bool IsBatchTracked, decimal? ReorderLevel, decimal? CostRate,
    string? Notes, bool IsActive, IReadOnlyList<ProductAttributeItem> Attributes, IReadOnlyList<Guid> BranchIds, IReadOnlyList<ProductUnitItem> Units,
    IReadOnlyList<ProductVariantItem> Variants, decimal? TaxPercent = null, string? Brand = null, string? HsCode = null, decimal? MinimumLevel = null,
    Guid? PreferredVendorId = null, string? PreferredVendorName = null, bool ScanRequired = false, string? ExternalQr = null, bool HasImage = false,
    bool MultiVendorBatch = false, Guid? MeasureCombinationId = null, TaxCategory TaxCategory = TaxCategory.Standard, string? LevelUnitCode = null);

/// <summary>One value of a variant: "Colour = Red".</summary>
public sealed record VariantValueRef(Guid AttributeId, string Attribute, Guid ValueId, string Value);

/// <summary>
/// A variant of the product. The default variant carries the product's SKU and has no values. Name: "Red · 1/2"".
/// Overrides null = the product's value; prices are per base unit. Used: stock or a document points at it.
/// </summary>
public sealed record ProductVariantItem(
    Guid Id, string Sku, bool IsDefault, bool IsActive, IReadOnlyList<VariantValueRef> Values, string? Name, decimal? WeightPerPieceG,
    decimal? CostRate, decimal? RetailPrice, decimal? WholesalePrice, decimal? DealerPrice, bool Used);

/// <summary>
/// A unit row to save. Standard: UnitId, optionally overridden by DefQty × DefRef ("U:{unit id}"). Pack: PackName defined by
/// DefQty × DefRef, where DefRef is "U:{unit id}" or "P:{name of a packing listed above}".
/// </summary>
public sealed record SaveProductUnit(
    ProductUnitKind Kind, Guid? UnitId, string? PackName, decimal? DefQty, string? DefRef, bool AllowLineOverride, bool IsActive,
    bool IsPurchaseDefault, bool IsSaleDefault, decimal? Retail, decimal? Wholesale, decimal? Dealer);

/// <param name="Sku">Empty on a new product: it takes the next number of the product code series (ITM-00001).</param>
/// <param name="CostRate">Cost of one base unit, by hand until purchases keep it.</param>
/// <param name="BranchIds">Branches that use the product; empty = every branch.</param>
/// <param name="Units">The unit grid. The base unit is added when missing.</param>
public sealed record SaveProductCommand(
    string Sku, string Name, string? NameUr, ProductType Type, Guid? CategoryId, Guid? FamilyId, Guid BaseUnitId, decimal? WeightPerPieceG,
    bool IsBatchTracked, decimal? ReorderLevel, decimal? CostRate, string? Notes, bool IsActive, IReadOnlyList<ProductAttributeItem> Attributes,
    IReadOnlyList<Guid> BranchIds, IReadOnlyList<SaveProductUnit> Units, decimal? TaxPercent = null, string? Brand = null, string? HsCode = null,
    decimal? MinimumLevel = null, Guid? PreferredVendorId = null, bool ScanRequired = false, string? ExternalQr = null, bool MultiVendorBatch = false, Guid? MeasureCombinationId = null,
    TaxCategory TaxCategory = TaxCategory.Standard, string? LevelUnitCode = null);

/// <summary>A product picture as a data URL for img tags and prints.</summary>
public sealed record ProductImageItem(string DataUrl, string ContentType, DateTimeOffset UpdatedAt);

/// <summary>
/// A quantity in one of the product's units, in its base unit (module 05: lines copy Factor and keep BaseQty).
/// Text: "2 Gross (288 Pcs)". Rates: per typed unit on each price list (set price, else base price × factor).
/// </summary>
public sealed record Conversion(
    Guid ProductId, Guid ProductUnitId, string UnitCode, decimal Qty, decimal Factor, decimal BaseQty, string BaseUnitCode, string Text,
    bool AllowLineOverride, decimal? RetailRate, decimal? WholesaleRate, decimal? DealerRate);

/// <summary>What a scanned or typed code points at: the product and its variant (the default variant for a product SKU).</summary>
public sealed record ProductLookup(Guid ProductId, string ProductName, Guid VariantId, string Sku, string? VariantName, bool IsDefault);

using EAS.PropertyERP.Core.Tenancy;

namespace EAS.PropertyERP.Core.Products;

/// <summary>What a product is to the business (ERP module 06). Decides the usual base unit and, later, its stock account.</summary>
public enum ProductType
{
    /// <summary>Bought, not made: brass rod 12 mm. Usually kept in KG.</summary>
    Raw = 1,
    /// <summary>Bought and used up: washers, seals, packing boxes.</summary>
    Consumable = 2,
    /// <summary>Made, used again in production: turned body before polishing.</summary>
    SemiFinished = 3,
    /// <summary>Made and sold: mora mechanism 1/2".</summary>
    Finished = 4,
    /// <summary>By-product, sold: brass chips (burada), brass sand. Usually kept in KG.</summary>
    Scrap = 5,
    /// <summary>Bought and sold as is.</summary>
    Trading = 6,
    /// <summary>Sold, never stocked: polishing or plating job work, labour, transport. No batches, no cost.</summary>
    Service = 7,
}

/// <summary>How sales tax treats a product (eas-accounts' Tax Category).</summary>
public enum TaxCategory
{
    /// <summary>Taxed: at the company's rate, or the product's own rate.</summary>
    Standard = 0,
    /// <summary>Taxable at 0% (exports, some supplies): on the tax return, no tax charged.</summary>
    ZeroRated = 1,
    /// <summary>Outside sales tax: no tax charged.</summary>
    Exempt = 2,
}

/// <summary>A row of a product's unit grid: a standard unit (from the units master) or the product's own packing.</summary>
public enum ProductUnitKind
{
    Standard = 1,
    Pack = 2,
}

/// <summary>Price lists a unit price can be set for (module 05 step 4).</summary>
public enum PriceList
{
    Retail = 1,
    Wholesale = 2,
    Dealer = 3,
}

/// <summary>Product category tree (Raw material › Brass rod, Finished goods › Mora mechanisms).</summary>
public class ProductCategory : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid? ParentId { get; set; }
    public string Name { get; set; } = default!;
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
}

/// <summary>One shape in many sizes ("Mora mechanism heavy"); its products are the variants (1/2", 3/4").</summary>
public class ProductFamily : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid? CategoryId { get; set; }
    public string Name { get; set; } = default!;
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
}

/// <summary>
/// A product or variant: its own SKU, units, prices, BOM and (later) stock. Stock is kept in <see cref="BaseUnitId"/>;
/// every other unit converts to it (eas-accounts M172 UOM_ItemSetting).
/// </summary>
public class Product : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    /// <summary>When the family has a category, it is the family's.</summary>
    public Guid? CategoryId { get; set; }
    public Guid? FamilyId { get; set; }
    public string Sku { get; set; } = default!;
    public string Name { get; set; } = default!;
    public string? NameUr { get; set; }
    public ProductType Type { get; set; }
    /// <summary>The stock unit, a standard unit of the units master.</summary>
    public Guid BaseUnitId { get; set; }
    /// <summary>Grams in one piece; lets a piece item be bought or sold by weight (and a KG item by the piece).</summary>
    public decimal? WeightPerPieceG { get; set; }
    public bool IsBatchTracked { get; set; }
    /// <summary>In the base unit.</summary>
    public decimal? ReorderLevel { get; set; }
    /// <summary>
    /// Cost of one base unit, typed by hand until purchases (module 08) keep it: a rod's price per KG, the chips rate per KG.
    /// A product with an active BOM costs what its BOM says instead.
    /// </summary>
    public decimal? CostRate { get; set; }
    /// <summary>Sales tax % of this product (0 = exempt); null = the company's rate on the document date.</summary>
    public decimal? TaxPercent { get; set; }
    /// <summary>Zero-rated and exempt keep <see cref="TaxPercent"/> at 0.</summary>
    public TaxCategory TaxCategory { get; set; }
    public string? Notes { get; set; }
    public string? Brand { get; set; }
    /// <summary>Customs (H.S.) code, for tax returns and imports.</summary>
    public string? HsCode { get; set; }
    /// <summary>In the base unit: below this the stock is short (the reorder level is when to buy).</summary>
    public decimal? MinimumLevel { get; set; }
    /// <summary>The unit the minimum and reorder levels are entered in (one of the product's unit codes); the levels stay in the base unit.</summary>
    public string? LevelUnitCode { get; set; }
    /// <summary>The vendor it is usually bought from; purchases may still use any vendor.</summary>
    public Guid? PreferredVendorId { get; set; }
    /// <summary>Document lines take this product only by scanning its barcode (eas-accounts ScanRequired).</summary>
    public bool ScanRequired { get; set; }
    /// <summary>Vendor mode "multi-vendor batch": bought from many vendors, each lot its own batch; turns on batches and scanning.</summary>
    public bool MultiVendorBatch { get; set; }
    /// <summary>The measurement template its units came from (null: set by hand).</summary>
    public Guid? MeasureCombinationId { get; set; }
    /// <summary>A QR printed by the maker or vendor, as read from it.</summary>
    public string? ExternalQr { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
}

/// <summary>A product's picture, kept apart so product lists never load it.</summary>
public class ProductImage : ITenantOwned
{
    public const int MaxBytes = 512 * 1024;
    public Guid TenantId { get; set; }
    public Guid ProductId { get; set; }
    public byte[] Data { get; set; } = default!;
    public string ContentType { get; set; } = default!;
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>A variant attribute as data (Size = 1/2", Finish = Chrome), so new measurements need no code change.</summary>
public class ProductAttribute : ITenantOwned
{
    public Guid TenantId { get; set; }
    public Guid ProductId { get; set; }
    public string Name { get; set; } = default!;
    public string Value { get; set; } = default!;
    public int SortOrder { get; set; }
}

/// <summary>Branches that use a product. A product with none is used by every branch.</summary>
public class ProductBranch : ITenantOwned
{
    public Guid TenantId { get; set; }
    public Guid ProductId { get; set; }
    public Guid BranchId { get; set; }
}

/// <summary>
/// A unit the product is bought, stocked or sold in (eas-accounts M172 UOM_ItemUnit).
/// <list type="bullet">
/// <item>Standard: a unit of the master. Uses the master's factor unless overridden for this product ("1 MON = 42 KG").</item>
/// <item>Pack: the product's own packing ("Packet of 500 = 500 Pcs", "Bag = 50 KG"), defined by a unit or a packing above it.</item>
/// </list>
/// Overrides and packings keep a FIXED factor in their group's smallest unit (<see cref="GroupFactor"/>), like the master.
/// A unit of the other group (KG on a piece item) converts through the product's weight per piece.
/// </summary>
public class ProductUnit : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid ProductId { get; set; }
    public ProductUnitKind Kind { get; set; }
    /// <summary>Standard rows.</summary>
    public Guid? UnitId { get; set; }
    /// <summary>Pack rows.</summary>
    public string? PackName { get; set; }
    public UnitGroup Group { get; set; }
    /// <summary>Pack, or a standard override: "1 X = DefQty × DefRef".</summary>
    public decimal? DefQty { get; set; }
    /// <summary>U:{unit id} or P:{pack name}.</summary>
    public string? DefRef { get; set; }
    /// <summary>"1 Bag = 50 KG" as shown.</summary>
    public string? DefText { get; set; }
    /// <summary>Pack or override: the group's smallest units in one of this, fixed at save. Null = the master's factor.</summary>
    public decimal? GroupFactor { get; set; }
    public bool IsOverride { get; set; }
    /// <summary>Packs: a document line may change the factor. Standard rows follow the master unit's switch.</summary>
    public bool AllowLineOverride { get; set; }
    public bool IsPurchaseDefault { get; set; }
    public bool IsSaleDefault { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>Price of one unit of a product on a price list. Missing = base unit price × factor.</summary>
public class ProductUnitPrice : ITenantOwned
{
    public Guid TenantId { get; set; }
    public Guid ProductUnitId { get; set; }
    public PriceList PriceList { get; set; }
    public decimal Price { get; set; }
}

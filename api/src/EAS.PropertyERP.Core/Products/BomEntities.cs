using EAS.PropertyERP.Core.Tenancy;

namespace EAS.PropertyERP.Core.Products;

/// <summary>How a BOM labour row is paid.</summary>
public enum LabourRateType
{
    /// <summary>Rate × the BOM's output pieces.</summary>
    PerPiece = 1,
    /// <summary>Rate × the hours the output takes.</summary>
    PerHour = 2,
}

/// <summary>How a BOM overhead row is charged.</summary>
public enum OverheadBasis
{
    /// <summary>Value × the BOM's output pieces.</summary>
    PerPiece = 1,
    /// <summary>Value % of the material cost.</summary>
    PercentOfMaterial = 2,
}

/// <summary>
/// One version of a made product's bill of materials (ERP module 06; eas-accounts PRD_BomMain): what <see cref="OutputQty"/>
/// of the product takes in materials, labour and overhead, less the scrap it gives back. One version per product is active;
/// production (module 09) explodes it.
/// </summary>
public class ProductBom : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid ProductId { get; set; }
    /// <summary>1, 2, 3… per product.</summary>
    public int Version { get; set; }
    /// <summary>In the product's base unit: "for 100 Pcs".</summary>
    public decimal OutputQty { get; set; }
    public bool IsActive { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
}

/// <summary>A material of a BOM: Qty in one of the component's units, and the scrap it is expected to leave ("4.2 KG rod → 0.6 KG chips").</summary>
public class ProductBomLine : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid BomId { get; set; }
    public Guid ComponentId { get; set; }
    /// <summary>One of the component's units.</summary>
    public Guid ProductUnitId { get; set; }
    public decimal Qty { get; set; }
    /// <summary>A scrap product (brass chips), kept in its base unit.</summary>
    public Guid? ScrapProductId { get; set; }
    public decimal? ScrapQty { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>A labour operation of a BOM (cutting, turning, threading, polishing, assembly).</summary>
public class ProductBomLabour : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid BomId { get; set; }
    public string Operation { get; set; } = default!;
    public LabourRateType RateType { get; set; }
    public decimal Rate { get; set; }
    /// <summary>Per-hour rows: hours for the whole output.</summary>
    public decimal? Hours { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>An overhead of a BOM (electricity, machine wear).</summary>
public class ProductBomOverhead : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid BomId { get; set; }
    public string Name { get; set; } = default!;
    public OverheadBasis Basis { get; set; }
    public decimal Value { get; set; }
    public int SortOrder { get; set; }
}

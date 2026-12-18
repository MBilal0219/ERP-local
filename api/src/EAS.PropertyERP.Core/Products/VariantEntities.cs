using EAS.PropertyERP.Core.Tenancy;

namespace EAS.PropertyERP.Core.Products;

/// <summary>
/// A company-wide variant attribute (Colour, Size, Finish), made once and used by any product (module 06, "variants under
/// one product"). Different from <see cref="ProductAttribute"/>, which describes a product (rod type) and makes no variants.
/// </summary>
public class VariantAttribute : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Name { get; set; } = default!;
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
}

/// <summary>One value of a variant attribute (Red; 1/2"). Its short code goes into variant SKUs and barcodes (RD, 12).</summary>
public class VariantAttributeValue : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid AttributeId { get; set; }
    public string Value { get; set; } = default!;
    public string Code { get; set; } = default!;
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>
/// A variant of a product: what stock, purchase, sale and production lines point at. Every product has one; a product
/// without colours or sizes has only its default variant, which carries the product's SKU and is never shown on its own.
/// Overrides left empty use the product's value.
/// </summary>
public class ProductVariant : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid ProductId { get; set; }
    /// <summary>Unique per company, across products' SKUs too.</summary>
    public string Sku { get; set; } = default!;
    public bool IsDefault { get; set; }
    public decimal? WeightPerPieceG { get; set; }
    public decimal? CostRate { get; set; }
    /// <summary>Price of one base unit on each list; null = the product's. Other units are this × their factor.</summary>
    public decimal? RetailPrice { get; set; }
    public decimal? WholesalePrice { get; set; }
    public decimal? DealerPrice { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>One attribute value of a variant (the variant "Red · 1/2"" has two rows).</summary>
public class ProductVariantValue : ITenantOwned
{
    public Guid TenantId { get; set; }
    public Guid VariantId { get; set; }
    public Guid AttributeId { get; set; }
    public Guid ValueId { get; set; }
}

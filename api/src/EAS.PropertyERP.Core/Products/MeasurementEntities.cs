using EAS.PropertyERP.Core.Tenancy;

namespace EAS.PropertyERP.Core.Products;

/// <summary>How a measurement template is entered (eas-accounts' Measurement Designer modes).</summary>
public enum MeasureMode
{
    /// <summary>One unit: bought, kept and sold in it.</summary>
    Single = 1,
    /// <summary>Count × size on every line: 20 than × 70 gaz = 1,400 gaz; stock and rates in the size unit.</summary>
    Dual = 2,
    /// <summary>Fixed levels, each holding so many of the level below: 1 carton = 12 box, 1 box = 10 pcs.</summary>
    Structured = 3,
}

/// <summary>
/// A measurement template ("Carton to Piece", "Than-Gazana"), made once in the Measurement Designer and picked on a product,
/// which then gets its units from the levels. The key is permanent; a template products use cannot be deleted.
/// </summary>
public class MeasureCombination : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Name { get; set; } = default!;
    /// <summary>Permanent code: CARTON_PIECE.</summary>
    public string Key { get; set; } = default!;
    public string? Description { get; set; }
    public MeasureMode Mode { get; set; }
    /// <summary>A new product starts with this template.</summary>
    public bool IsDefault { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
}

/// <summary>
/// One level of a template, top first. Single: the unit. Dual: the count (a caption, THAN, with its usual size) then the
/// size unit. Structured: levels from the largest down to the base unit; Qty = how many of the next level one holds.
/// A level is a unit of measure, or (Dual count, Structured upper levels) a caption that becomes the product's own packing.
/// </summary>
public class MeasureCombinationLevel : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid CombinationId { get; set; }
    public int SortOrder { get; set; }
    public string Caption { get; set; } = default!;
    public Guid? UnitId { get; set; }
    /// <summary>Structured: how many of the next level one of this holds. Dual count: its usual size in the size unit.</summary>
    public decimal? Qty { get; set; }
    /// <summary>Lines are priced and entered in this level by default (the product's default purchase and sale unit).</summary>
    public bool IsRateUnit { get; set; }
    /// <summary>Documents may use this level.</summary>
    public bool AllowTransaction { get; set; } = true;
}

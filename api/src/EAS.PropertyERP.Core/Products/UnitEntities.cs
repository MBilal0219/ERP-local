using EAS.PropertyERP.Core.Tenancy;

namespace EAS.PropertyERP.Core.Products;

/// <summary>What a unit measures. Units convert only inside their group; each group has one smallest unit (factor 1).</summary>
public enum UnitGroup
{
    /// <summary>Smallest unit: gram.</summary>
    Weight = 1,
    /// <summary>Smallest unit: millilitre.</summary>
    Volume = 2,
    /// <summary>Smallest unit: millimetre.</summary>
    Length = 3,
    /// <summary>Smallest unit: piece.</summary>
    Count = 4,
}

/// <summary>
/// A unit of measure (ERP module 05; eas-accounts M172 UOM_Unit). Defined the way people say it, "1 X = DefQty × DefUnit"
/// (DefUnit another unit of the same group), and saved as a FIXED factor to the group's smallest unit: Ton = 1000 KG stays
/// 1,000,000 g even if KG is later redefined, so every unit stands on its own. The group's smallest unit has no definer.
/// A product's own packings (Packet of 500, Bag = 50 KG) belong to the product (module 06), not here.
/// </summary>
public class MeasureUnit : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public UnitGroup Group { get; set; }
    public string Name { get; set; } = default!;
    /// <summary>Short name printed on documents: KG, Pcs, Gross.</summary>
    public string Code { get; set; } = default!;
    public decimal DefQty { get; set; } = 1;
    public Guid? DefUnitId { get; set; }
    /// <summary>How many of the group's smallest unit make one of this unit, fixed when saved.</summary>
    public decimal GroupFactor { get; set; } = 1;
    /// <summary>The group's smallest unit: factor 1, never deleted, never switched off.</summary>
    public bool IsGroupBase { get; set; }
    /// <summary>A product may give this unit its own factor (e.g. a MON of 42 KG for one item).</summary>
    public bool AllowItemOverride { get; set; } = true;
    /// <summary>A document line may change the factor (market reality), with the right permission.</summary>
    public bool AllowLineOverride { get; set; } = true;
    /// <summary>Seeded standard unit (may still be renamed or redefined by the tenant).</summary>
    public bool IsSystem { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
}

/// <summary>A standard unit as seeded for every tenant: "1 Code = DefQty DefCode".</summary>
public sealed record StandardUnit(UnitGroup Group, string Name, string Code, decimal DefQty, string? DefCode, bool ItemOverride, int SortOrder);

public static class StandardUnits
{
    /// <summary>eas-accounts' standard set (M172 UOM_Unit_SeedStandard), Gross named for the brass trade. Definers come first.</summary>
    public static IReadOnlyList<StandardUnit> All { get; } =
    [
        new(UnitGroup.Weight, "Gram", "Gram", 1, null, false, 40),
        new(UnitGroup.Weight, "Ratti", "Ratti", 0.1215m, "Gram", true, 10),
        new(UnitGroup.Weight, "Masha", "Masha", 8, "Ratti", true, 20),
        new(UnitGroup.Weight, "Tola", "Tola", 12, "Masha", true, 30),
        new(UnitGroup.Weight, "Kilogram", "KG", 1000, "Gram", false, 50),
        new(UnitGroup.Weight, "Mon (Maund)", "MON", 40, "KG", true, 60),
        new(UnitGroup.Weight, "Ton", "Ton", 1000, "KG", true, 70),
        new(UnitGroup.Volume, "Millilitre", "ml", 1, null, false, 10),
        new(UnitGroup.Volume, "Litre", "Liter", 1000, "ml", false, 20),
        new(UnitGroup.Volume, "Gallon", "Gallon", 3.785411784m, "Liter", true, 30),
        new(UnitGroup.Volume, "Drum", "Drum", 200, "Liter", true, 40),
        new(UnitGroup.Length, "Millimetre", "mm", 1, null, false, 10),
        new(UnitGroup.Length, "Inch", "Inch", 25.4m, "mm", false, 20),
        new(UnitGroup.Length, "Foot", "Foot", 12, "Inch", false, 30),
        new(UnitGroup.Length, "Gaz (Yard)", "Gaz", 3, "Foot", false, 40),
        new(UnitGroup.Length, "Metre", "Meter", 1000, "mm", false, 50),
        new(UnitGroup.Count, "Piece", "Pcs", 1, null, false, 10),
        new(UnitGroup.Count, "Dozen", "Dozen", 12, "Pcs", false, 20),
        new(UnitGroup.Count, "Gross (Gurz)", "Gross", 12, "Dozen", false, 30),
    ];
}

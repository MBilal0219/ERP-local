using EAS.PropertyERP.Core.Products;

namespace EAS.PropertyERP.Modules.Products.Measurements;

/// <summary>One level as the designer and the product form show it. UnitCode is null for a caption-only level (a packing).</summary>
public sealed record MeasureLevelItem(string Caption, Guid? UnitId, string? UnitCode, decimal? Qty, bool IsRateUnit, bool AllowTransaction);

/// <summary>A template with its levels top first; Summary reads "1 Carton = 12 Box · 1 Box = 10 Pcs". ProductCount: products using it.</summary>
public sealed record MeasureCombinationItem(
    Guid Id, string Name, string Key, string? Description, MeasureMode Mode, bool IsDefault, bool IsActive, int ProductCount,
    Guid BaseUnitId, string Summary, IReadOnlyList<MeasureLevelItem> Levels);

public sealed record SaveMeasureLevel(string Caption, Guid? UnitId, decimal? Qty, bool IsRateUnit, bool AllowTransaction);

public sealed record SaveMeasureCombinationCommand(
    string Name, string Key, string? Description, MeasureMode Mode, bool IsDefault, bool IsActive, IReadOnlyList<SaveMeasureLevel> Levels);

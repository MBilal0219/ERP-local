using EAS.PropertyERP.Core.Products;

namespace EAS.PropertyERP.Modules.Products.Boms;

/// <summary>A material: Qty in one of the component's units; optionally the scrap it leaves, in the scrap product's base unit.</summary>
public sealed record SaveBomLine(Guid ComponentId, Guid ProductUnitId, decimal Qty, Guid? ScrapProductId, decimal? ScrapQty);

/// <summary>Hours: per-hour rows only, for the whole output.</summary>
public sealed record SaveBomLabour(string Operation, LabourRateType RateType, decimal Rate, decimal? Hours);

public sealed record SaveBomOverhead(string Name, OverheadBasis Basis, decimal Value);

/// <param name="OutputQty">What the BOM makes, in the product's base unit ("100 Pcs").</param>
public sealed record SaveBomCommand(
    decimal OutputQty, string? Notes, IReadOnlyList<SaveBomLine> Lines, IReadOnlyList<SaveBomLabour> Labour, IReadOnlyList<SaveBomOverhead> Overheads);

/// <summary>
/// A material as the BOM shows it. BaseQty: Qty in the component's base unit. UnitCost: the component's cost per base unit;
/// CostSource: "bom" (its own active BOM), "rate" (its cost rate) or "none" (no cost yet, counted as 0).
/// ScrapRate: the scrap product's cost rate; ScrapValue is taken off the cost.
/// </summary>
public sealed record BomLineItem(
    Guid ComponentId, string ComponentSku, string ComponentName, Guid ProductUnitId, string UnitCode, decimal Qty, decimal Factor, decimal BaseQty,
    string BaseUnitCode, decimal? UnitCost, string CostSource, decimal Amount,
    Guid? ScrapProductId, string? ScrapName, string? ScrapUnitCode, decimal? ScrapQty, decimal? ScrapRate, decimal ScrapValue);

public sealed record BomLabourItem(string Operation, LabourRateType RateType, decimal Rate, decimal? Hours, decimal Amount);

public sealed record BomOverheadItem(string Name, OverheadBasis Basis, decimal Value, decimal Amount);

/// <summary>
/// Standard cost (module 06): Total = Material + Labour + Overhead − ScrapValue; CostPerUnit = Total / OutputQty.
/// Missing: what has no cost yet ("Brass rod 12 mm has no cost rate"), counted as 0.
/// </summary>
public sealed record BomCost(
    decimal Material, decimal Labour, decimal Overhead, decimal ScrapValue, decimal Total, decimal OutputQty, decimal CostPerUnit, IReadOnlyList<string> Missing);

/// <summary>A BOM version. A preview has an empty Id and version 0.</summary>
public sealed record BomDetail(
    Guid Id, Guid ProductId, int Version, decimal OutputQty, string BaseUnitCode, bool IsActive, string? Notes, DateTimeOffset? CreatedAt,
    DateTimeOffset? UpdatedAt, IReadOnlyList<BomLineItem> Lines, IReadOnlyList<BomLabourItem> Labour, IReadOnlyList<BomOverheadItem> Overheads,
    BomCost Cost);

public sealed record BomListItem(
    Guid Id, int Version, decimal OutputQty, string BaseUnitCode, bool IsActive, int LineCount, decimal CostPerUnit, int MissingCount,
    DateTimeOffset CreatedAt, DateTimeOffset? UpdatedAt);

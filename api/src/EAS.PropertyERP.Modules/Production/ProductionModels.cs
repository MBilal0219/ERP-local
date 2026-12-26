using EAS.PropertyERP.Core.Production;

namespace EAS.PropertyERP.Modules.Production;

public static class ProductionErrors
{
    public const string Invalid = "production_invalid";
    public const string NotFound = "production_not_found";
    public const string InUse = "production_in_use";
}

/// <summary>A product that can be made: it has an active BOM. OutputQty: what the BOM makes, in the product's base unit.</summary>
public sealed record MakeableProduct(Guid Id, string Sku, string Name, string BaseUnitCode, Guid BomId, int BomVersion, decimal OutputQty, decimal CostPerUnit);

/// <param name="PlannedQty">How many to make, in the product's base unit.</param>
public sealed record SaveProductionOrderCommand(
    Guid ProductId, decimal PlannedQty, DateOnly Date, Guid RawStoreId, Guid FinishedStoreId, Guid? ContractorPartyId, string? Notes);

/// <summary>One material to issue, in its base unit.</summary>
public sealed record IssueLineInput(Guid ProductId, decimal Qty);

public sealed record IssueMaterialCommand(DateOnly Date, IReadOnlyList<IssueLineInput> Lines);

public sealed record ScrapInput(Guid ProductId, decimal Qty);

/// <param name="LabourCost">The contractor's labour for this order (prefilled from the BOM rate × good pieces).</param>
/// <param name="VariantId">The colour / size made, for a product that has them; null = none.</param>
public sealed record FinishProductionCommand(DateOnly Date, decimal GoodQty, decimal RejectedQty, decimal LabourCost, IReadOnlyList<ScrapInput> Scrap, Guid? VariantId = null);

/// <summary>
/// A material of the plan: Required for the planned quantity, Available now in the raw store, Issued so far (base units).
/// StandardCost: the BOM's cost of Required.
/// </summary>
public sealed record PlanMaterial(
    Guid ProductId, string Sku, string Name, string UnitCode, decimal Required, decimal Available, decimal Issued, decimal IssuedValue, decimal StandardCost);

/// <summary>Scrap the BOM expects for the planned quantity, at the scrap product's cost rate.</summary>
public sealed record PlanScrap(Guid ProductId, string Name, string UnitCode, decimal Qty, decimal Rate);

/// <summary>
/// What an order needs, worked out from the product's active BOM for a quantity: materials (with stock in the raw store),
/// labour per piece, the scrap it gives back and the standard cost per piece. Writes nothing.
/// </summary>
public sealed record ProductionPlan(
    Guid ProductId, string ProductName, string BaseUnitCode, Guid BomId, int BomVersion, decimal PlannedQty, IReadOnlyList<PlanMaterial> Materials,
    IReadOnlyList<PlanScrap> Scrap, decimal LabourPerPiece, decimal StandardUnitCost, IReadOnlyList<string> Missing);

public sealed record ProductionListItem(
    Guid Id, string OrderNo, DateOnly Date, ProductionStatus Status, Guid ProductId, string ProductName, string BaseUnitCode, decimal PlannedQty,
    decimal GoodQty, decimal UnitCost, decimal StandardUnitCost, string RawStoreName, string FinishedStoreName, Guid BranchId);

public sealed record ProductionIssueItem(Guid Id, DateOnly Date, decimal Value, string? VoucherNo);

public sealed record ProductionScrapItem(Guid ProductId, string Name, string UnitCode, decimal Qty, decimal Rate, decimal Value);

/// <summary>An order with its steps: the plan (materials needed vs issued vs in stock), the issues, and when finished the cost sheet.</summary>
public sealed record ProductionDetail(
    Guid Id, string OrderNo, DateOnly Date, ProductionStatus Status, Guid BranchId,
    Guid ProductId, string ProductName, string BaseUnitCode, Guid BomId, int BomVersion, decimal PlannedQty,
    Guid RawStoreId, string RawStoreName, Guid FinishedStoreId, string FinishedStoreName, Guid? ContractorPartyId, string? ContractorName, string? Notes,
    decimal StandardUnitCost, decimal LabourPerPiece,
    IReadOnlyList<PlanMaterial> Materials, IReadOnlyList<PlanScrap> PlannedScrap, IReadOnlyList<ProductionIssueItem> Issues,
    DateOnly? CompletedDate, decimal GoodQty, decimal RejectedQty, decimal MaterialCost, decimal LabourCost, decimal ScrapValue, decimal TotalCost,
    decimal UnitCost, string? FinishVoucherNo, IReadOnlyList<ProductionScrapItem> Scrap, DateOnly? CancelDate, string? CancelReason,
    DateTimeOffset CreatedAt, string? OutputVariantName);

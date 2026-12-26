using EAS.PropertyERP.Core.Tenancy;

namespace EAS.PropertyERP.Core.Production;

/// <summary>Where a production order is in its steps: plan → issue materials → finish (goods in) → done.</summary>
public enum ProductionStatus
{
    /// <summary>Planned: nothing has moved yet; it can be edited or deleted.</summary>
    Planned = 1,
    /// <summary>Material has gone from the raw store into work in progress; more can be issued.</summary>
    InProgress = 2,
    /// <summary>Finished goods and scrap received; work in progress is back to zero.</summary>
    Completed = 3,
    /// <summary>Cancelled: whatever moved went back and its vouchers were reversed.</summary>
    Cancelled = 4,
}

/// <summary>
/// A production order (ERP module 09): make <see cref="PlannedQty"/> of a product by its BOM, taking materials from
/// <see cref="RawStoreId"/> and putting the goods into <see cref="FinishedStoreId"/>. Issues and the finish move stock only
/// through the stock ledger (DocId = this order) and post through vouchers, so stock and money never disagree.
/// Quantities are in base units. The actual cost per piece is worked out when it is finished.
/// </summary>
public class ProductionOrder : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid BranchId { get; set; }
    public int Number { get; set; }
    public string OrderNo { get; set; } = default!;
    public DateOnly Date { get; set; }
    public ProductionStatus Status { get; set; } = ProductionStatus.Planned;

    public Guid ProductId { get; set; }
    public Guid BomId { get; set; }
    public decimal PlannedQty { get; set; }
    public Guid RawStoreId { get; set; }
    public Guid FinishedStoreId { get; set; }
    /// <summary>The karigar / contractor whose labour is charged to the order (paid through their own account).</summary>
    public Guid? ContractorPartyId { get; set; }
    public string? Notes { get; set; }

    /// <summary>Standard cost per piece from the BOM when planned: what the actual cost is compared with.</summary>
    public decimal StandardUnitCost { get; set; }

    // Filled when finished.
    public DateOnly? CompletedDate { get; set; }
    public decimal GoodQty { get; set; }
    public decimal RejectedQty { get; set; }
    public decimal MaterialCost { get; set; }
    public decimal LabourCost { get; set; }
    public decimal ScrapValue { get; set; }
    public decimal TotalCost { get; set; }
    public decimal UnitCost { get; set; }
    public Guid? OutputBatchId { get; set; }
    public Guid? FinishEntryId { get; set; }

    public DateOnly? CancelDate { get; set; }
    public string? CancelReason { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }

    public List<ProductionMaterial> Materials { get; set; } = [];
    public List<ProductionIssue> Issues { get; set; } = [];
    public List<ProductionScrap> Scrap { get; set; } = [];
}

/// <summary>A material the order needs: the BOM line scaled to the planned quantity (base units of the material).</summary>
public class ProductionMaterial : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid OrderId { get; set; }
    public int LineNo { get; set; }
    public Guid ProductId { get; set; }
    public decimal PlannedQty { get; set; }
    /// <summary>What has been issued so far (base units) and its value at batch cost.</summary>
    public decimal IssuedQty { get; set; }
    public decimal IssuedValue { get; set; }
}

/// <summary>One issue of materials from the raw store (an order can have several). Its voucher moves the value into WIP.</summary>
public class ProductionIssue : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid OrderId { get; set; }
    public DateOnly Date { get; set; }
    public decimal Value { get; set; }
    public Guid? JournalEntryId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
}

/// <summary>Scrap recovered when the order is finished (chips, brass sand), received at the scrap product's cost rate.</summary>
public class ProductionScrap : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid OrderId { get; set; }
    public Guid ProductId { get; set; }
    public decimal Qty { get; set; }
    public decimal Rate { get; set; }
    public decimal Value { get; set; }
    public Guid? BatchId { get; set; }
}

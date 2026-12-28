using EAS.PropertyERP.Core.Tenancy;

namespace EAS.PropertyERP.Core.Purchasing;

public enum PurchaseStatus
{
    /// <summary>Saved, still editable; no stock, no voucher.</summary>
    Draft = 1,
    /// <summary>Stock received as batches, vendor credited. Never edited.</summary>
    Posted = 2,
    /// <summary>Posted, then taken back: its batches left the store and its vouchers were reversed.</summary>
    Cancelled = 3,
}

/// <summary>What a purchase document is: goods and bill together, the goods only, or the bill of goods already received.</summary>
public enum PurchaseKind
{
    /// <summary>Goods received and the vendor's bill on one document: stock in at landed cost, vendor credited.</summary>
    Direct = 1,
    /// <summary>Goods received note: stock in at the agreed rate, credited to "goods received, not billed" until its bill comes.</summary>
    Grn = 2,
    /// <summary>The vendor's bill of posted GRN lines: no stock, the vendor credited, any rate difference to purchase price differences.</summary>
    Bill = 3,
    /// <summary>Goods sent back to the vendor from posted purchase or bill lines: stock out of the same batch, the vendor debited (a debit note).</summary>
    Return = 4,
}

/// <summary>How freight, other charges and the bill discount are spread over the lines' batch cost.</summary>
public enum LandedCostBasis
{
    /// <summary>In proportion to each line's amount.</summary>
    Value = 1,
    /// <summary>In proportion to each line's quantity in base units (weight for rods bought by the kg).</summary>
    Quantity = 2,
}

/// <summary>
/// A purchase from a vendor (ERP module 08): goods received and the vendor's bill in one document.
/// Posting makes one stock batch per line at its landed cost and credits the vendor's own account.
/// </summary>
public class Purchase : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid BranchId { get; set; }
    public Guid StoreId { get; set; }
    public Guid VendorPartyId { get; set; }
    public PurchaseStatus Status { get; set; } = PurchaseStatus.Draft;
    public PurchaseKind Kind { get; set; } = PurchaseKind.Direct;
    /// <summary>Given when posted; drafts have none.</summary>
    public int? Number { get; set; }
    public string? PurchaseNo { get; set; }
    public DateOnly Date { get; set; }
    /// <summary>The vendor's own bill number.</summary>
    public string? VendorBillNo { get; set; }
    public DateOnly? DueDate { get; set; }
    /// <summary>Transport receipt (bilty) and vehicle, as on eas-accounts' purchase bill.</summary>
    public string? BiltyNo { get; set; }
    public string? VehicleNo { get; set; }
    /// <summary>Gate entry of the goods, the driver and the transport company (GRN and return).</summary>
    public string? GatePassNo { get; set; }
    public string? DriverName { get; set; }
    public string? Transporter { get; set; }
    public string? Notes { get; set; }

    /// <summary>Sum of the lines' amounts (after line discounts).</summary>
    public decimal Subtotal { get; set; }
    /// <summary>Discount on the whole bill; lowers the batch cost like the charges raise it.</summary>
    public decimal Discount { get; set; }
    public decimal Freight { get; set; }
    public decimal OtherCharges { get; set; }
    public LandedCostBasis LandedBasis { get; set; } = LandedCostBasis.Value;
    /// <summary>Sales tax paid on the lines (input tax): claimed back, so it is not part of the batch cost.</summary>
    public decimal TaxTotal { get; set; }
    /// <summary>What the vendor is owed: subtotal − discount + freight + other charges + tax.</summary>
    public decimal Total { get; set; }

    /// <summary>Paid when bought, from a cash or bank account; posted as its own payment voucher.</summary>
    public decimal PaidAmount { get; set; }
    public Guid? PaidFromAccountId { get; set; }

    public Guid? JournalEntryId { get; set; }
    public Guid? PaymentEntryId { get; set; }
    public DateTimeOffset? PostedAt { get; set; }
    public Guid? PostedByUserId { get; set; }
    public DateOnly? CancelDate { get; set; }
    public string? CancelReason { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public List<PurchaseLine> Lines { get; set; } = [];
}

public class PurchaseLine : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid PurchaseId { get; set; }
    public int LineNo { get; set; }
    public Guid ProductId { get; set; }
    /// <summary>The product's variant (its default variant when it has no colours or sizes).</summary>
    public Guid VariantId { get; set; }
    public Guid ProductUnitId { get; set; }
    /// <summary>As bought, in the line's unit.</summary>
    public decimal Qty { get; set; }
    public decimal Factor { get; set; }
    public decimal BaseQty { get; set; }
    /// <summary>Price per line unit.</summary>
    public decimal Rate { get; set; }
    public decimal DiscountPercent { get; set; }
    /// <summary>Line discount in money (from the percent, or typed).</summary>
    public decimal DiscountAmount { get; set; }
    /// <summary>qty × rate − discount.</summary>
    public decimal Amount { get; set; }
    /// <summary>The sales tax rate when the line was saved, kept for the record (see SaleLine.TaxPercent).</summary>
    public decimal TaxPercent { get; set; }
    public decimal TaxAmount { get; set; }
    /// <summary>This line's share of freight + other charges − bill discount.</summary>
    public decimal LandedShare { get; set; }
    /// <summary>Posted: cost per base unit of its batch, (amount + landed share) / base qty.</summary>
    public decimal? UnitCost { get; set; }
    /// <summary>Lot no. typed by the user; empty = "{PurchaseNo}/{line}".</summary>
    public string? BatchNo { get; set; }
    /// <summary>Expiry and manufacturing date of the lot (Inventory control → batch expiry); copied to its batch on post.</summary>
    public DateOnly? Expiry { get; set; }
    public DateOnly? MfgDate { get; set; }
    public Guid? BatchId { get; set; }
    /// <summary>GRN line: the purchase order line it receives against.</summary>
    public Guid? OrderLineId { get; set; }
    /// <summary>Bill line: the GRN line it bills (qty, unit and batch come from it).</summary>
    public Guid? GrnLineId { get; set; }
    /// <summary>Return line: the posted purchase or bill line it sends back (unit, colour / size and batch come from it).</summary>
    public Guid? ReturnOfLineId { get; set; }
    public string? WeightSlipNo { get; set; }
    public string? Notes { get; set; }
}

public enum PurchaseOrderStatus
{
    /// <summary>Waiting for goods.</summary>
    Open = 1,
    /// <summary>No more goods expected (all received, or the rest not wanted). Can be opened again.</summary>
    Closed = 2,
}

/// <summary>
/// What was ordered from a vendor (module 08). Moves no stock and posts no voucher; GRNs receive against its lines,
/// and what is still to come is worked out from them. Changed or deleted only while nothing has been received on it.
/// </summary>
public class PurchaseOrder : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid BranchId { get; set; }
    /// <summary>Where the goods are to be delivered; a GRN may still take them into another store of the branch.</summary>
    public Guid StoreId { get; set; }
    public Guid VendorPartyId { get; set; }
    public PurchaseOrderStatus Status { get; set; } = PurchaseOrderStatus.Open;
    public int Number { get; set; }
    public string OrderNo { get; set; } = "";
    public DateOnly Date { get; set; }
    public DateOnly? ExpectedDate { get; set; }
    public string? Notes { get; set; }
    /// <summary>Sum of qty × rate of the lines.</summary>
    public decimal Total { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public List<PurchaseOrderLine> Lines { get; set; } = [];
}

public class PurchaseOrderLine : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid OrderId { get; set; }
    public int LineNo { get; set; }
    public Guid ProductId { get; set; }
    public Guid VariantId { get; set; }
    public Guid ProductUnitId { get; set; }
    public decimal Qty { get; set; }
    public decimal Factor { get; set; }
    public decimal BaseQty { get; set; }
    /// <summary>Agreed price per line unit; the GRN starts from it.</summary>
    public decimal Rate { get; set; }
    public decimal Amount { get; set; }
    public string? Notes { get; set; }
}

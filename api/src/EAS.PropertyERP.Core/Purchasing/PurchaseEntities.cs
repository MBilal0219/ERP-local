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
    public string? WeightSlipNo { get; set; }
    public string? Notes { get; set; }
}

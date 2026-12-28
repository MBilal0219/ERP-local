using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Purchasing;

namespace EAS.PropertyERP.Modules.Purchasing;

/// <param name="Rate">Price per unit of the line.</param>
/// <param name="DiscountPercent">Line discount as a percent of qty × rate; ignored when <paramref name="DiscountAmount"/> is given.</param>
/// <param name="BatchNo">Lot no.; empty = "{PurchaseNo}/{line}".</param>
public sealed record PurchaseLineInput(
    Guid ProductId, Guid ProductUnitId, decimal Qty, decimal Rate, decimal? DiscountPercent = null, decimal? DiscountAmount = null,
    string? BatchNo = null, string? WeightSlipNo = null, string? Notes = null, Guid? VariantId = null, DateOnly? Expiry = null, DateOnly? MfgDate = null,
    Guid? OrderLineId = null, Guid? GrnLineId = null, Guid? ReturnOfLineId = null);

/// <param name="Kind">Direct (goods and bill), Grn (goods only), Bill (of GRN lines: each line names its <c>GrnLineId</c>; qty, unit and lot come from it)
/// or Return (each line names the posted purchase or bill line it sends back in <c>ReturnOfLineId</c>; unit and batch come from it).</param>
public sealed record SavePurchaseCommand(
    Guid VendorPartyId, Guid StoreId, DateOnly Date, string? VendorBillNo, DateOnly? DueDate, string? BiltyNo, string? VehicleNo, string? Notes,
    decimal Discount, decimal Freight, decimal OtherCharges, LandedCostBasis LandedBasis, decimal PaidAmount, Guid? PaidFromAccountId,
    IReadOnlyList<PurchaseLineInput> Lines, PurchaseKind Kind = PurchaseKind.Direct, string? GatePassNo = null, string? DriverName = null,
    string? Transporter = null);

/// <param name="Outstanding">Posted bills: what is still owed on it, after the vendor's payments (oldest bill first).</param>
/// <param name="BilledLines">GRN: how many of its lines are on a bill (draft or posted).</param>
public sealed record PurchaseListItem(
    Guid Id, PurchaseStatus Status, string? PurchaseNo, DateOnly Date, Guid VendorPartyId, string VendorName, string? VendorBillNo, Guid BranchId,
    string StoreName, int LineCount, decimal Total, decimal PaidAmount, decimal? Outstanding, DateOnly? DueDate, string? VoucherNo,
    PurchaseKind Kind = PurchaseKind.Direct, int? BilledLines = null);

public sealed record PurchaseLineItem(
    Guid Id, int LineNo, Guid ProductId, string Sku, string ProductName, ProductType ProductType, Guid ProductUnitId, string UnitCode,
    decimal Qty, decimal Factor, decimal BaseQty, string BaseUnitCode, decimal Rate, decimal DiscountPercent, decimal DiscountAmount, decimal Amount,
    decimal LandedShare, decimal? UnitCost, string? BatchNo, Guid? BatchId, string? WeightSlipNo, string? Notes, Guid VariantId, string VariantSku,
    string? VariantName, decimal TaxPercent = 0, decimal TaxAmount = 0, DateOnly? Expiry = null, DateOnly? MfgDate = null,
    Guid? OrderLineId = null, string? OrderNo = null, Guid? GrnLineId = null, string? GrnNo = null, decimal? GrnRate = null,
    Guid? ReturnOfLineId = null, string? ReturnOfNo = null, decimal? WeighedBaseQty = null);

/// <param name="CanCancel">Posted and none of its stock has been used yet.</param>
public sealed record PurchaseDetail(
    Guid Id, PurchaseStatus Status, string? PurchaseNo, DateOnly Date, Guid VendorPartyId, string VendorName, Guid VendorAccountId,
    string? VendorBillNo, DateOnly? DueDate, string? BiltyNo, string? VehicleNo, string? Notes, Guid BranchId, string BranchName, Guid StoreId,
    string StoreName, decimal Subtotal, decimal Discount, decimal Freight, decimal OtherCharges, LandedCostBasis LandedBasis, decimal Total,
    decimal PaidAmount, Guid? PaidFromAccountId, string? PaidFromName, decimal? Outstanding, Guid? JournalEntryId, string? VoucherNo,
    Guid? PaymentEntryId, string? PaymentVoucherNo, DateTimeOffset? PostedAt, DateOnly? CancelDate, string? CancelReason, bool CanCancel,
    DateTimeOffset CreatedAt, IReadOnlyList<PurchaseLineItem> Lines, decimal TaxTotal = 0, PurchaseKind Kind = PurchaseKind.Direct,
    IReadOnlyList<PurchaseLink>? Bills = null, string? GatePassNo = null, string? DriverName = null, string? Transporter = null,
    IReadOnlyList<PurchaseLink>? Returns = null);

/// <summary>A bill a GRN's lines are on, or a return that sends lines of a purchase back.</summary>
public sealed record PurchaseLink(Guid Id, string? PurchaseNo, PurchaseStatus Status);

/// <summary>A posted GRN line no bill has taken yet (drafts count as taken), for the bill form.</summary>
public sealed record UnbilledGrnLine(Guid GrnId, string GrnNo, DateOnly Date, Guid StoreId, string StoreName, PurchaseLineItem Line);

/// <summary>A posted purchase or bill line of the vendor with some left to send back; <c>Returned</c> counts draft returns too.</summary>
public sealed record ReturnableLine(Guid PurchaseId, string PurchaseNo, DateOnly Date, Guid StoreId, string StoreName, PurchaseLineItem Line, decimal Returned);

/// <summary>The vendor's latest posted rate of a product in one colour / size and unit.</summary>
public sealed record LastPurchaseRate(Guid VariantId, Guid ProductUnitId, decimal Rate, DateOnly Date, string? PurchaseNo);

/// <summary>One vendor bill (or opening / journal credit) still owed, oldest first.</summary>
public sealed record PayableBill(
    Guid EntryId, string VoucherNo, DateOnly Date, DateOnly DueDate, Guid? PurchaseId, string? Reference, decimal Amount, decimal Outstanding,
    int DaysOverdue);

/// <summary>A vendor's payable split by how late it is. <c>Balance</c> &lt; 0 = an advance paid to the vendor.</summary>
public sealed record PayablesRow(
    Guid PartyId, string Code, string Name, Guid AccountId, int? CreditDays, decimal Balance, decimal NotDue, decimal Days1To30,
    decimal Days31To60, decimal Days61To90, decimal Over90, DateOnly? OldestDue);

public sealed record PayablesReport(DateOnly AsOf, IReadOnlyList<PayablesRow> Rows, decimal Total, decimal Advances);

/// <summary>What saving the bill would make its sales tax and total.</summary>
public sealed record PurchasePreview(decimal TaxTotal, decimal Total);

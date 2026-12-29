using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Sales;

namespace EAS.PropertyERP.Modules.Sales;

/// <param name="Rate">Price per unit of the line.</param>
/// <param name="DiscountPercent">Line discount as a percent of qty × rate; ignored when <paramref name="DiscountAmount"/> is given.</param>
/// <param name="BatchId">Take only this batch; null = FIFO.</param>
/// <param name="VariantId">The colour or size sold; needed when the product has variants.</param>
/// <param name="IsReturn">The goods come back (an R line).</param>
/// <param name="ReturnOfLineId">Return line: the posted invoice line they were sold on; its product, unit, rate, discount and tax are used.</param>
public sealed record SaleLineInput(
    Guid ProductId, Guid ProductUnitId, decimal Qty, decimal Rate, decimal? DiscountPercent = null, decimal? DiscountAmount = null,
    Guid? BatchId = null, string? Notes = null, Guid? VariantId = null, bool IsReturn = false, Guid? ReturnOfLineId = null);

/// <param name="CustomerPartyId">Null = walk-in cash customer: <paramref name="ReceivedAmount"/> must be the whole total.</param>
public sealed record SaveSaleCommand(
    Guid? CustomerPartyId, string? WalkInName, string? WalkInPhone, Guid StoreId, DateOnly Date, PriceList PriceList, DateOnly? DueDate,
    string? CustomerRef, string? BiltyNo, string? VehicleNo, string? Notes, decimal Discount, decimal Freight, decimal ReceivedAmount,
    Guid? ReceivedAccountId, IReadOnlyList<SaleLineInput> Lines, SaleKind Kind = SaleKind.Invoice);

/// <param name="Outstanding">Posted credit invoices: what is still to be received on it (oldest invoice paid first).</param>
/// <param name="Profit">Posted: subtotal − discount − cost.</param>
public sealed record SaleListItem(
    Guid Id, SaleStatus Status, string? InvoiceNo, DateOnly Date, Guid? CustomerPartyId, string CustomerName, Guid BranchId, string StoreName,
    int LineCount, decimal Total, decimal ReceivedAmount, decimal? Outstanding, decimal? Profit, DateOnly? DueDate, string? VoucherNo,
    SaleKind Kind = SaleKind.Invoice, decimal ReturnTotal = 0);

public sealed record SaleLineBatchItem(Guid BatchId, string BatchNo, decimal BaseQty, decimal UnitCost, decimal Value);

public sealed record SaleLineItem(
    Guid Id, int LineNo, Guid ProductId, string Sku, string ProductName, string? ProductNameUr, ProductType ProductType, Guid ProductUnitId,
    string UnitCode, decimal Qty, decimal Factor, decimal BaseQty, string BaseUnitCode, decimal Rate, decimal DiscountPercent, decimal DiscountAmount,
    decimal Amount, Guid? BatchId, string? BatchNo, decimal? CostAmount, decimal? Profit, string? Notes, IReadOnlyList<SaleLineBatchItem> Batches,
    Guid VariantId, string VariantSku, string? VariantName, decimal TaxPercent = 0, decimal TaxAmount = 0, bool IsReturn = false,
    Guid? ReturnOfLineId = null, string? ReturnOfNo = null);

/// <summary>A document that took goods of this invoice back.</summary>
public sealed record SaleReturnLink(Guid Id, SaleKind Kind, SaleStatus Status, string? No, DateOnly Date);

/// <param name="PreviousBalance">Customer's balance before this invoice (posted: as it was just before; draft: now).</param>
public sealed record SaleDetail(
    Guid Id, SaleStatus Status, string? InvoiceNo, DateOnly Date, Guid? CustomerPartyId, string CustomerName, string? CustomerNameUr,
    Guid? CustomerAccountId, string? CustomerPhone, string? CustomerAddress, string? WalkInName, string? WalkInPhone, PriceList PriceList,
    DateOnly? DueDate, string? CustomerRef, string? BiltyNo, string? VehicleNo, string? Notes, Guid BranchId, string BranchName, Guid StoreId,
    string StoreName, decimal Subtotal, decimal Discount, decimal Freight, decimal Total, decimal ReceivedAmount, Guid? ReceivedAccountId,
    string? ReceivedAccountName, decimal? CostTotal, decimal? Profit, decimal? Outstanding, decimal? CustomerBalance, decimal? CreditLimit,
    Guid? JournalEntryId, string? VoucherNo, Guid? ReceiptEntryId, string? ReceiptVoucherNo, DateTimeOffset? PostedAt, DateOnly? CancelDate,
    string? CancelReason, DateTimeOffset CreatedAt, IReadOnlyList<SaleLineItem> Lines, decimal TaxTotal = 0,
    string? CustomerNtn = null, string? CustomerStrn = null, SaleKind Kind = SaleKind.Invoice, IReadOnlyList<SaleReturnLink>? Returns = null,
    bool CanCancel = false);

/// <summary>A posted invoice line goods can still come back on. Quantities in the base unit; <c>Returned</c> counts drafts too.</summary>
public sealed record ReturnableSaleLine(
    Guid LineId, Guid SaleId, string InvoiceNo, DateOnly Date, Guid ProductId, string Sku, string ProductName, Guid VariantId, string? VariantName,
    Guid ProductUnitId, string UnitCode, decimal Factor, decimal Qty, decimal BaseQty, decimal Returned, decimal Rate, decimal TaxPercent, string BaseUnitCode);

/// <summary>What posting would do, without writing: the cost each line would take (FIFO) and what to warn about.</summary>
/// <param name="Short">Not enough stock for the line; <paramref name="Available"/> is what the store has.</param>
public sealed record SalePreviewLine(int LineNo, decimal BaseQty, decimal? Cost, decimal? Profit, bool Short, decimal Available, bool BelowCost);

/// <param name="Warnings">Plain sentences; <paramref name="Blocked"/> = posting would be refused (a stop rule, or not enough stock).</param>
public sealed record SalePreview(
    decimal Subtotal, decimal Total, decimal? Cost, decimal? Profit, decimal? CustomerBalance, decimal? NewBalance, decimal? CreditLimit,
    IReadOnlyList<SalePreviewLine> Lines, IReadOnlyList<string> Warnings, bool Blocked, decimal TaxTotal = 0);

/// <summary>One customer bill (or opening / journal debit) still to be received, oldest first.</summary>
public sealed record ReceivableBill(
    Guid EntryId, string VoucherNo, DateOnly Date, DateOnly DueDate, Guid? SaleId, string? Reference, decimal Amount, decimal Outstanding,
    int DaysOverdue);

/// <summary>A customer's receivable split by how late it is. <c>Balance</c> &lt; 0 = an advance received from the customer.</summary>
public sealed record ReceivablesRow(
    Guid PartyId, string Code, string Name, Guid AccountId, int? CreditDays, decimal? CreditLimit, decimal Balance, decimal NotDue,
    decimal Days1To30, decimal Days31To60, decimal Days61To90, decimal Over90, DateOnly? OldestDue);

public sealed record ReceivablesReport(DateOnly AsOf, IReadOnlyList<ReceivablesRow> Rows, decimal Total, decimal Advances);

public sealed record SalesSettingsItem(
    SaleRuleMode CreditLimit, SaleRuleMode BelowCost, PriceList DefaultPriceList, bool PolicyAllowManualRate = true, bool ReturnWithoutInvoice = true);

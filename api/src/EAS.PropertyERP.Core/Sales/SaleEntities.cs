using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Tenancy;

namespace EAS.PropertyERP.Core.Sales;

public enum SaleStatus
{
    /// <summary>Saved, still editable; no stock out, no voucher.</summary>
    Draft = 1,
    /// <summary>Stock issued (FIFO), customer debited, cost and profit fixed. Never edited.</summary>
    Posted = 2,
    /// <summary>Posted, then taken back: its batches came back to the store and its vouchers were reversed.</summary>
    Cancelled = 3,
}

/// <summary>An invoice (its lines may also take goods back, eas-accounts' S / R lines), or a return (credit note) of goods only.</summary>
public enum SaleKind
{
    Invoice = 1,
    /// <summary>Sales return (SRT): every line takes goods back; the customer is credited.</summary>
    Return = 2,
}

/// <summary>
/// A sales invoice (ERP module 10): goods out of one store and the customer's bill in one document. Posting takes the
/// stock FIFO (or from the batch a line names), fixes each line's cost and debits the customer's own account; a walk-in
/// cash sale (no customer) is paid in full when made.
/// </summary>
public class SaleInvoice : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid BranchId { get; set; }
    public Guid StoreId { get; set; }
    /// <summary>Null = walk-in cash customer.</summary>
    public Guid? CustomerPartyId { get; set; }
    /// <summary>Walk-in only: the name and phone printed on the bill.</summary>
    public string? WalkInName { get; set; }
    public string? WalkInPhone { get; set; }
    public PriceList PriceList { get; set; } = PriceList.Retail;
    public SaleKind Kind { get; set; } = SaleKind.Invoice;
    public SaleStatus Status { get; set; } = SaleStatus.Draft;
    /// <summary>Given when posted; drafts have none.</summary>
    public int? Number { get; set; }
    public string? InvoiceNo { get; set; }
    public DateOnly Date { get; set; }
    public DateOnly? DueDate { get; set; }
    /// <summary>The customer's own order / reference no.</summary>
    public string? CustomerRef { get; set; }
    /// <summary>Transport receipt (bilty) and vehicle, as on eas-accounts' sale bill.</summary>
    public string? BiltyNo { get; set; }
    public string? VehicleNo { get; set; }
    public string? Notes { get; set; }

    /// <summary>Sum of the lines' amounts (after line discounts), return lines taken off: below 0 when more goes back than is sold.</summary>
    public decimal Subtotal { get; set; }
    /// <summary>Discount on the whole bill.</summary>
    public decimal Discount { get; set; }
    /// <summary>Freight charged to the customer.</summary>
    public decimal Freight { get; set; }
    /// <summary>Sales tax of all lines (each line keeps its own rate).</summary>
    public decimal TaxTotal { get; set; }
    /// <summary>What the customer owes: subtotal − discount + freight + tax. Below 0 = the customer is credited.</summary>
    public decimal Total { get; set; }

    /// <summary>Received when sold, into a cash or bank account (below 0 = paid back). Walk-in: always the total.</summary>
    public decimal ReceivedAmount { get; set; }
    public Guid? ReceivedAccountId { get; set; }

    /// <summary>Posted: the batch cost of everything sold, less the cost of what came back. Profit = subtotal − discount − cost.</summary>
    public decimal? CostTotal { get; set; }

    public Guid? JournalEntryId { get; set; }
    public Guid? ReceiptEntryId { get; set; }
    public DateTimeOffset? PostedAt { get; set; }
    public Guid? PostedByUserId { get; set; }
    public DateOnly? CancelDate { get; set; }
    public string? CancelReason { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public List<SaleLine> Lines { get; set; } = [];
}

public class SaleLine : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid SaleInvoiceId { get; set; }
    public int LineNo { get; set; }
    public Guid ProductId { get; set; }
    /// <summary>The product's variant (its default variant when it has no colours or sizes).</summary>
    public Guid VariantId { get; set; }
    public Guid ProductUnitId { get; set; }
    /// <summary>As sold, in the line's unit (3 GROSS).</summary>
    public decimal Qty { get; set; }
    public decimal Factor { get; set; }
    /// <summary>In the product's base unit (432 PCS).</summary>
    public decimal BaseQty { get; set; }
    /// <summary>Price per line unit.</summary>
    public decimal Rate { get; set; }
    public decimal DiscountPercent { get; set; }
    /// <summary>Line discount in money (from the percent, or typed).</summary>
    public decimal DiscountAmount { get; set; }
    /// <summary>qty × rate − discount.</summary>
    public decimal Amount { get; set; }
    /// <summary>The sales tax rate when the line was saved: the product's own, else the company's rate on the invoice date. Kept for the record.</summary>
    public decimal TaxPercent { get; set; }
    /// <summary>Tax on the line amount less its share of the bill discount.</summary>
    public decimal TaxAmount { get; set; }
    /// <summary>Take only this batch; null = FIFO (oldest first).</summary>
    public Guid? BatchId { get; set; }
    /// <summary>Posted: the batch cost of the line (one or more batches).</summary>
    public decimal? CostAmount { get; set; }
    public string? Notes { get; set; }
    /// <summary>The line takes goods back (eas-accounts' R line); its amount, tax and cost count against the invoice.</summary>
    public bool IsReturn { get; set; }
    /// <summary>Return line: the posted invoice line the goods were sold on (its batches, cost, rate and tax are used). Null = without invoice.</summary>
    public Guid? ReturnOfLineId { get; set; }
    public List<SaleLineBatch> Batches { get; set; } = [];
}

/// <summary>One batch a posted line took stock from (a return line: put it back into): a line can use two batches when the first runs out.</summary>
public class SaleLineBatch : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid SaleLineId { get; set; }
    public Guid BatchId { get; set; }
    public decimal BaseQty { get; set; }
    public decimal UnitCost { get; set; }
    public decimal Value { get; set; }
}

/// <summary>How hard a sales rule is: a warning the user can go past, or a stop.</summary>
public enum SaleRuleMode
{
    Warn = 1,
    Block = 2,
}

/// <summary>
/// The company's sales rules (one row per company; no row = the defaults), like eas-accounts' Sales Control screen.
/// Stock can never go below zero, so there is no "allow negative stock" switch.
/// </summary>
public class SalesSettings : ITenantOwned
{
    public Guid TenantId { get; set; }
    /// <summary>A sale that takes the customer past the credit limit.</summary>
    public SaleRuleMode CreditLimit { get; set; } = SaleRuleMode.Warn;
    /// <summary>A line sold for less than its batch cost.</summary>
    public SaleRuleMode BelowCost { get; set; } = SaleRuleMode.Warn;
    public PriceList DefaultPriceList { get; set; } = PriceList.Retail;
    /// <summary>Price policy: an invoice may change an item's policy rate (off: the policy rate is fixed).</summary>
    public bool PolicyAllowManualRate { get; set; } = true;
    /// <summary>Goods may come back without their invoice (walk-in, old stock): into the product's latest batch at its cost.</summary>
    public bool ReturnWithoutInvoice { get; set; } = true;
    public DateTimeOffset? UpdatedAt { get; set; }
    public Guid? UpdatedByUserId { get; set; }
}

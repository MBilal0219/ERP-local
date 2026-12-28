using EAS.PropertyERP.Core.Tenancy;

namespace EAS.PropertyERP.Core.Stock;

/// <summary>What a store holds. Decides nothing in the books (the product's type picks the stock account); it orders and labels stores.</summary>
public enum StoreKind
{
    Raw = 1,
    Floor = 2,
    Finished = 3,
    Scrap = 4,
    General = 5,
}

/// <summary>A place stock is kept in a branch: raw store, factory floor, finished store, scrap yard (ERP module 07).</summary>
public class Store : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid BranchId { get; set; }
    public string Name { get; set; } = default!;
    public StoreKind Kind { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
}

/// <summary>
/// A user who may work a store (eas-accounts' Store Users). A store with none is open to everyone in its branch; with some,
/// only to them and to stock managers. What they may do there still comes from their roles.
/// </summary>
public class StoreUser : ITenantOwned
{
    public Guid TenantId { get; set; }
    public Guid StoreId { get; set; }
    public Guid UserId { get; set; }
}

/// <summary>
/// A lot: every receipt of stock (opening, purchase, production output, scrap recovery, count gain) is one batch with its own
/// cost per base unit. The sale price is never stored here: it comes from the price list, so old stock sold at today's
/// price shows its true profit. A batch keeps its cost wherever it is moved.
/// </summary>
public class StockBatch : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid ProductId { get; set; }
    /// <summary>The product's variant (its default variant when it has no colours or sizes).</summary>
    public Guid VariantId { get; set; }
    /// <summary>Unique per product.</summary>
    public string BatchNo { get; set; } = default!;
    /// <summary>The document kind that brought it in (<see cref="StockDocTypes"/>).</summary>
    public string SourceType { get; set; } = default!;
    public Guid SourceId { get; set; }
    public DateOnly ReceivedDate { get; set; }
    /// <summary>Per base unit.</summary>
    public decimal UnitCost { get; set; }
    /// <summary>Base units received.</summary>
    public decimal QtyIn { get; set; }
    public DateOnly? Expiry { get; set; }
    public DateOnly? MfgDate { get; set; }
    /// <summary>For reports: "bought at 1,950/kg, now 2,200/kg".</summary>
    public decimal? LastPurchasePrice { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// One movement of one batch in one store, in base units. The only source of truth for stock: balances are sums of it.
/// Written by the document's post, in the same transaction as its voucher; never edited.
/// </summary>
public class StockLedgerEntry : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    /// <summary>Order of writing (FIFO ties, running balances).</summary>
    public long Seq { get; set; }
    public Guid BranchId { get; set; }
    public Guid StoreId { get; set; }
    public Guid ProductId { get; set; }
    /// <summary>The product's variant (its default variant when it has no colours or sizes).</summary>
    public Guid VariantId { get; set; }
    public Guid BatchId { get; set; }
    public string DocType { get; set; } = default!;
    public Guid DocId { get; set; }
    public Guid? DocLineId { get; set; }
    public string? DocNo { get; set; }
    public DateOnly Date { get; set; }
    public decimal QtyIn { get; set; }
    public decimal QtyOut { get; set; }
    public decimal UnitCost { get; set; }
    public decimal ValueIn { get; set; }
    public decimal ValueOut { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Stock documents of this module. Purchasing, production and sales keep their own documents and only write the ledger.</summary>
public enum StockDocumentKind
{
    Opening = 1,
    Transfer = 2,
    /// <summary>A stock count: book quantity vs counted, the difference posted as gain or loss.</summary>
    Adjustment = 3,
}

/// <summary>Opening stock, a transfer between stores (or branches), or a stock count. Posted when saved; immutable.</summary>
public class StockDocument : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public StockDocumentKind Kind { get; set; }
    public Guid BranchId { get; set; }
    public Guid StoreId { get; set; }
    /// <summary>Transfers: the receiving store (may be in another branch).</summary>
    public Guid? ToStoreId { get; set; }
    public Guid? ToBranchId { get; set; }
    public int Number { get; set; }
    public string DocNo { get; set; } = default!;
    public DateOnly Date { get; set; }
    public string? Notes { get; set; }
    /// <summary>Value moved: opening value, transfer value, or net gain (+) / loss (−) of a count.</summary>
    public decimal Value { get; set; }
    public Guid? JournalEntryId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
    public List<StockDocumentLine> Lines { get; set; } = [];
}

public class StockDocumentLine : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid DocumentId { get; set; }
    public int LineNo { get; set; }
    public Guid ProductId { get; set; }
    /// <summary>The product's variant (its default variant when it has no colours or sizes).</summary>
    public Guid VariantId { get; set; }
    public Guid ProductUnitId { get; set; }
    /// <summary>As typed, in the line's unit. Counts: the counted quantity.</summary>
    public decimal Qty { get; set; }
    public decimal Factor { get; set; }
    public decimal BaseQty { get; set; }
    /// <summary>Counts: the book quantity in base units when counted.</summary>
    public decimal? BookQty { get; set; }
    /// <summary>Opening and count gains: cost per base unit of the new batch.</summary>
    public decimal? UnitCost { get; set; }
    /// <summary>Issues: the batch the user chose instead of FIFO.</summary>
    public Guid? BatchId { get; set; }
    public string? BatchNo { get; set; }
    /// <summary>Value in (+) or out (−) of the line.</summary>
    public decimal Value { get; set; }
    public string? Notes { get; set; }
}

/// <summary>StockLedgerEntry.DocType / StockBatch.SourceType.</summary>
public static class StockDocTypes
{
    public const string Opening = "OPENING";
    public const string Grn = "GRN";
    /// <summary>A cancelled purchase taking its untouched batches back out.</summary>
    public const string GrnCancel = "GRN_CANCEL";
    public const string PurchaseReturn = "PURCHASE_RETURN";
    /// <summary>A cancelled purchase return bringing its goods back into the same batches.</summary>
    public const string PurchaseReturnCancel = "PURCH_RETURN_CANCEL";   // DocType holds 20
    /// <summary>A posted purchase or GRN line weighed again: its batch's quantity changes, its value does not.</summary>
    public const string WeightFix = "WEIGHT_FIX";
    public const string ProductionIssue = "PROD_ISSUE";
    public const string ProductionOutput = "PROD_OUTPUT";
    public const string ScrapRecovery = "SCRAP_RECOVERY";
    /// <summary>A cancelled production order: issued material back into its store, and its untouched goods and scrap out.</summary>
    public const string ProductionCancel = "PROD_CANCEL";
    public const string Sale = "SALE";
    /// <summary>A cancelled sales invoice bringing its batches back into the store, at their own cost.</summary>
    public const string SaleCancel = "SALE_CANCEL";
    public const string SaleReturn = "SALE_RETURN";
    /// <summary>A cancelled sale whose return lines take their goods out of the batches again.</summary>
    public const string SaleReturnCancel = "SALE_RET_CANCEL";
    public const string ScrapSale = "SCRAP_SALE";
    public const string TransferOut = "TRANSFER_OUT";
    public const string TransferIn = "TRANSFER_IN";
    public const string Adjustment = "ADJUSTMENT";
}

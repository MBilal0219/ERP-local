using EAS.PropertyERP.Core.Products;

namespace EAS.PropertyERP.Modules.Stock.Reports;

/// <param name="StoreId">Null when the row sums every store.</param>
/// <param name="AvgCost">Value ÷ quantity per base unit; null at zero quantity.</param>
/// <param name="Low">At or below the product's reorder level.</param>
/// <param name="Variants">Products with colours or sizes: the row split by variant (empty otherwise).</param>
public sealed record StockBalanceRow(
    Guid ProductId, string Sku, string Name, ProductType Type, string? CategoryPath, string BaseUnitCode, Guid? StoreId, string? StoreName, string? BranchName,
    decimal Qty, decimal Value, decimal? AvgCost, int Batches, decimal? ReorderLevel, bool Low, IReadOnlyList<StockVariantRow> Variants);

/// <summary>One variant's stock. Name: "Red · 1/2""; null for the default variant (stock from before the product had variants).</summary>
public sealed record StockVariantRow(Guid VariantId, string Sku, string? Name, bool IsDefault, bool IsActive, decimal Qty, decimal Value);

public sealed record StockBalanceReport(IReadOnlyList<StockBalanceRow> Rows, decimal TotalValue);

/// <summary>One batch in one store.</summary>
/// <param name="SourceDocNo">The document that brought the batch in.</param>
public sealed record StockBatchRow(
    Guid BatchId, string BatchNo, DateOnly ReceivedDate, string SourceType, string? SourceDocNo, decimal UnitCost, decimal? LastPurchasePrice,
    decimal QtyReceived, Guid StoreId, string StoreName, string BranchName, decimal Qty, decimal Value, DateOnly? Expiry, Guid VariantId,
    string? VariantName);

public sealed record StockMovementRow(
    long Seq, DateOnly Date, string DocType, Guid DocId, string? DocNo, string StoreName, string BatchNo, decimal QtyIn, decimal QtyOut, decimal UnitCost,
    decimal ValueIn, decimal ValueOut, decimal BalanceQty, decimal BalanceValue);

public sealed record StockMovementReport(
    Guid ProductId, string Sku, string Name, string BaseUnitCode, decimal OpeningQty, decimal OpeningValue, IReadOnlyList<StockMovementRow> Rows,
    decimal ClosingQty, decimal ClosingValue);

/// <summary>A product's batches in a store, oldest first, and what an issue of Qty would take (FIFO).</summary>
/// <summary>One dated batch with stock in a store, for the batch expiry report. Status: Expired, Near or Ok.</summary>
public sealed record BatchExpiryRow(
    Guid BatchId, string BatchNo, Guid ProductId, string Sku, string ProductName, string? VariantName, Guid StoreId, string StoreName, DateOnly? MfgDate,
    DateOnly Expiry, int DaysLeft, string Status, decimal Qty, string BaseUnitCode, decimal Value);

public sealed record StockPickPreview(
    IReadOnlyList<Ledger.BatchBalance> Batches, decimal Available, IReadOnlyList<Ledger.StockPart> Parts, decimal Value, string? Shortage);

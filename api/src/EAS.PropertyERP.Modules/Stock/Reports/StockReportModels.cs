using EAS.PropertyERP.Core.Products;

namespace EAS.PropertyERP.Modules.Stock.Reports;

/// <param name="StoreId">Null when the row sums every store.</param>
/// <param name="AvgCost">Value ÷ quantity per base unit; null at zero quantity.</param>
/// <param name="Low">At or below the product's reorder level.</param>
public sealed record StockBalanceRow(
    Guid ProductId, string Sku, string Name, ProductType Type, string? CategoryPath, string BaseUnitCode, Guid? StoreId, string? StoreName, string? BranchName,
    decimal Qty, decimal Value, decimal? AvgCost, int Batches, decimal? ReorderLevel, bool Low);

public sealed record StockBalanceReport(IReadOnlyList<StockBalanceRow> Rows, decimal TotalValue);

/// <summary>One batch in one store.</summary>
/// <param name="SourceDocNo">The document that brought the batch in.</param>
public sealed record StockBatchRow(
    Guid BatchId, string BatchNo, DateOnly ReceivedDate, string SourceType, string? SourceDocNo, decimal UnitCost, decimal? LastPurchasePrice,
    decimal QtyReceived, Guid StoreId, string StoreName, string BranchName, decimal Qty, decimal Value, DateOnly? Expiry);

public sealed record StockMovementRow(
    long Seq, DateOnly Date, string DocType, Guid DocId, string? DocNo, string StoreName, string BatchNo, decimal QtyIn, decimal QtyOut, decimal UnitCost,
    decimal ValueIn, decimal ValueOut, decimal BalanceQty, decimal BalanceValue);

public sealed record StockMovementReport(
    Guid ProductId, string Sku, string Name, string BaseUnitCode, decimal OpeningQty, decimal OpeningValue, IReadOnlyList<StockMovementRow> Rows,
    decimal ClosingQty, decimal ClosingValue);

/// <summary>A product's batches in a store, oldest first, and what an issue of Qty would take (FIFO).</summary>
public sealed record StockPickPreview(
    IReadOnlyList<Ledger.BatchBalance> Batches, decimal Available, IReadOnlyList<Ledger.StockPart> Parts, decimal Value, string? Shortage);

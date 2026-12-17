namespace EAS.PropertyERP.Modules.Stock.Ledger;

/// <summary>Stock coming in: a new batch at its own cost per base unit.</summary>
/// <param name="BatchNo">Null = "{DocNo}/{n}".</param>
public sealed record StockReceipt(
    Guid StoreId, Guid ProductId, decimal BaseQty, decimal UnitCost, DateOnly Date, string DocType, Guid DocId, Guid? DocLineId, string? DocNo,
    string? BatchNo = null, DateOnly? Expiry = null, decimal? LastPurchasePrice = null, string? Notes = null, decimal? Value = null);

/// <summary>Stock going out of a store: FIFO (oldest batch first), or only the chosen batch.</summary>
public sealed record StockIssue(
    Guid StoreId, Guid ProductId, decimal BaseQty, DateOnly Date, string DocType, Guid DocId, Guid? DocLineId, string? DocNo, Guid? BatchId = null);

/// <summary>One batch's share of a movement: its quantity at that batch's cost.</summary>
public sealed record StockPart(Guid BatchId, string BatchNo, DateOnly ReceivedDate, decimal Qty, decimal UnitCost, decimal Value);

/// <summary>What one batch has left in one store.</summary>
public sealed record BatchBalance(Guid BatchId, string BatchNo, DateOnly ReceivedDate, decimal UnitCost, decimal Qty, decimal Value);

namespace EAS.PropertyERP.Modules.Stock.Ledger;

/// <summary>Stock coming in: a new batch at its own cost per base unit.</summary>
/// <param name="BatchNo">Null = "{DocNo}/{n}".</param>
/// <param name="VariantId">Null = the product's default variant.</param>
public sealed record StockReceipt(
    Guid StoreId, Guid ProductId, decimal BaseQty, decimal UnitCost, DateOnly Date, string DocType, Guid DocId, Guid? DocLineId, string? DocNo,
    string? BatchNo = null, DateOnly? Expiry = null, decimal? LastPurchasePrice = null, string? Notes = null, decimal? Value = null, Guid? VariantId = null, DateOnly? MfgDate = null);

/// <summary>Stock going out of a store: FIFO (oldest batch first) of the variant, or only the chosen batch. VariantId null = the default variant.</summary>
/// <param name="AllowExpired">Expired stock may go too (goods sent back to their vendor), even while the company blocks issuing it.</param>
public sealed record StockIssue(
    Guid StoreId, Guid ProductId, decimal BaseQty, DateOnly Date, string DocType, Guid DocId, Guid? DocLineId, string? DocNo, Guid? BatchId = null,
    Guid? VariantId = null, bool AllowExpired = false);

/// <summary>One batch's share of a movement: its quantity at that batch's cost.</summary>
public sealed record StockPart(Guid BatchId, string BatchNo, DateOnly ReceivedDate, decimal Qty, decimal UnitCost, decimal Value);

/// <summary>What one batch has left in one store.</summary>
public sealed record BatchBalance(Guid BatchId, string BatchNo, DateOnly ReceivedDate, decimal UnitCost, decimal Qty, decimal Value, DateOnly? Expiry = null);

/// <summary>Batches a store can issue, in issue order, and what is held back because it expired.</summary>
public sealed record IssuableStock(IReadOnlyList<BatchBalance> Batches, decimal ExpiredQty);

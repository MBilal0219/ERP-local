using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Stock;

namespace EAS.PropertyERP.Modules.Stock.Documents;

/// <param name="Qty">In the line's unit. Counts: the counted quantity (0 allowed).</param>
/// <param name="Rate">Opening and count gains: cost of one of the line's unit. Count gains without it take the latest batch cost.</param>
/// <param name="BatchId">Transfers and count losses: take only this batch instead of FIFO.</param>
/// <param name="BatchNo">Opening: the lot number on the bag or bundle; empty = the document number and line.</param>
/// <param name="VariantId">The colour or size; needed when the product has variants.</param>
public sealed record StockLineInput(
    Guid ProductId, Guid ProductUnitId, decimal Qty, decimal? Rate, Guid? BatchId, string? BatchNo, string? Notes, Guid? VariantId = null,
    DateOnly? Expiry = null, DateOnly? MfgDate = null);

public sealed record PostOpeningCommand(Guid StoreId, DateOnly Date, string? Notes, IReadOnlyList<StockLineInput> Lines);

public sealed record PostTransferCommand(Guid FromStoreId, Guid ToStoreId, DateOnly Date, string? Notes, IReadOnlyList<StockLineInput> Lines);

/// <summary>Counted quantities of one store; each line's difference from the book is posted as a gain or a loss.</summary>
public sealed record PostCountCommand(Guid StoreId, DateOnly Date, string? Notes, IReadOnlyList<StockLineInput> Lines);

public sealed record StockDocumentListItem(
    Guid Id, StockDocumentKind Kind, string DocNo, DateOnly Date, Guid BranchId, string StoreName, string? ToStoreName, string? ToBranchName,
    int Lines, decimal Value, string? VoucherNo, string? Notes);

/// <summary>One batch's share of a line, as the stock ledger recorded it. Direction: In or Out.</summary>
public sealed record StockLinePart(string Direction, Guid BatchId, string BatchNo, string StoreName, decimal Qty, decimal UnitCost, decimal Value);

/// <param name="Difference">Counts: counted − book, in base units.</param>
public sealed record StockDocumentLineItem(
    Guid Id, int LineNo, Guid ProductId, string Sku, string ProductName, ProductType ProductType, Guid ProductUnitId, string UnitCode, decimal Qty,
    decimal Factor, decimal BaseQty, string BaseUnitCode, decimal? BookQty, decimal? Difference, decimal? UnitCost, string? BatchNo, decimal Value,
    string? Notes, IReadOnlyList<StockLinePart> Parts, Guid VariantId, string VariantSku, string? VariantName);

public sealed record StockDocumentDetail(
    Guid Id, StockDocumentKind Kind, string DocNo, DateOnly Date, Guid BranchId, string BranchName, Guid StoreId, string StoreName,
    Guid? ToStoreId, string? ToStoreName, string? ToBranchName, decimal Value, Guid? JournalEntryId, string? VoucherNo, string? Notes,
    DateTimeOffset CreatedAt, IReadOnlyList<StockDocumentLineItem> Lines);

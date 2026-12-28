using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Tenancy;

namespace EAS.PropertyERP.Core.Company;

/// <summary>When a series' counter starts again from 1.</summary>
public enum SeriesReset
{
    Never = 0,
    /// <summary>Every financial year; the pattern must hold {FY}.</summary>
    FiscalYear = 1,
    /// <summary>Every calendar month; the pattern must hold {MM} and a year.</summary>
    Month = 2,
}

/// <summary>
/// Numbering series of one document type (eas-accounts INV_SeriesSetup): Prefix + zero-padded counter + Suffix.
/// BranchId null = every branch; a branch's own active series wins over it. One active series per type and branch.
/// Prefix and suffix may hold {FY} (2627), {YYYY}, {YY} and {MM}, filled from the document date.
/// </summary>
public class DocumentSeries : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid? BranchId { get; set; }
    public string DocumentType { get; set; } = default!;
    public string Name { get; set; } = default!;
    public string Prefix { get; set; } = "";
    public string? Suffix { get; set; }
    public int Digits { get; set; } = 5;
    public SeriesReset Reset { get; set; }
    public bool IsActive { get; set; } = true;
    public string? Remarks { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
}

/// <summary>Last number taken in one period of a series ("" = never resets, "2627" = a financial year, "202612" = a month).</summary>
public class DocumentSeriesCounter : ITenantOwned
{
    public Guid TenantId { get; set; }
    public Guid SeriesId { get; set; }
    public string PeriodKey { get; set; } = "";
    public int LastNumber { get; set; }
}

public sealed record DocumentTypeInfo(string Code, string Name, string Module, string DefaultPrefix, SeriesReset DefaultReset);

/// <summary>Documents that take their number from a series. Each module adds its own here (sales invoice, GRN, …).</summary>
public static class DocumentTypes
{
    private static DocumentTypeInfo Voucher(string code, string name) => new(code, name, ErpModules.Accounts, code + "-{FY}-", SeriesReset.FiscalYear);

    public static IReadOnlyList<DocumentTypeInfo> All { get; } =
    [
        Voucher(VoucherTypes.Journal, "Journal voucher"),
        Voucher(VoucherTypes.CashReceipt, "Cash receipt voucher"),
        Voucher(VoucherTypes.CashPayment, "Cash payment voucher"),
        Voucher(VoucherTypes.BankReceipt, "Bank receipt voucher"),
        Voucher(VoucherTypes.BankPayment, "Bank payment voucher"),
        Voucher(VoucherTypes.Contra, "Transfer (contra) voucher"),
        Voucher(VoucherTypes.Opening, "Opening voucher"),
        Voucher(VoucherTypes.ChequeReceived, "Cheque received voucher"),
        Voucher(VoucherTypes.ChequeIssued, "Cheque issued voucher"),
        Voucher(VoucherTypes.Stock, "Stock voucher"),
        Voucher(VoucherTypes.Purchase, "Purchase voucher"),
        Voucher(VoucherTypes.GoodsReceived, "Goods received voucher"),
        Voucher(VoucherTypes.PurchaseReturn, "Purchase return voucher"),
        Voucher(VoucherTypes.Sale, "Sale voucher"),
        Voucher(VoucherTypes.SaleReturn, "Sales return voucher"),
        new(StockOpening, "Opening stock", ErpModules.Stock, "OST-{FY}-", SeriesReset.FiscalYear),
        new(StockTransfer, "Stock transfer", ErpModules.Stock, "STN-{FY}-", SeriesReset.FiscalYear),
        new(StockCount, "Stock count", ErpModules.Stock, "SCN-{FY}-", SeriesReset.FiscalYear),
        new(Purchase, "Purchase", ErpModules.Purchasing, "PUR-{FY}-", SeriesReset.FiscalYear),
        new(PurchaseOrder, "Purchase order", ErpModules.Purchasing, "PO-{FY}-", SeriesReset.FiscalYear),
        new(GoodsReceipt, "Goods received note (GRN)", ErpModules.Purchasing, "GRN-{FY}-", SeriesReset.FiscalYear),
        new(PurchaseReturn, "Purchase return", ErpModules.Purchasing, "PRT-{FY}-", SeriesReset.FiscalYear),
        new(SaleInvoice, "Sales invoice", ErpModules.Sales, "INV-{FY}-", SeriesReset.FiscalYear),
        new(SaleReturn, "Sales return", ErpModules.Sales, "SRT-{FY}-", SeriesReset.FiscalYear),
        new(Production, "Production order", ErpModules.Production, "PRD-{FY}-", SeriesReset.FiscalYear),
        new(ProductCode, "Product code (SKU)", ErpModules.Products, "ITM-", SeriesReset.Never),
    ];

    public const string StockOpening = "OST";
    public const string StockTransfer = "STN";
    public const string StockCount = "SCN";
    public const string Purchase = "PUR";
    public const string PurchaseOrder = "PO";
    public const string GoodsReceipt = "GRN";
    public const string PurchaseReturn = "PRT";
    public const string SaleInvoice = "SIN";
    public const string SaleReturn = "SRT";
    public const string Production = "PRD";
    /// <summary>A product saved with no SKU takes the next number of this series.</summary>
    public const string ProductCode = "ITM";

    private static readonly Dictionary<string, DocumentTypeInfo> ByCode = All.ToDictionary(t => t.Code);

    public static DocumentTypeInfo? Find(string code) => ByCode.GetValueOrDefault(code);
}

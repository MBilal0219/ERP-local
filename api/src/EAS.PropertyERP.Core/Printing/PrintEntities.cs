using EAS.PropertyERP.Core.Tenancy;

namespace EAS.PropertyERP.Core.Printing;

/// <summary>The documents and reports a module prints (module 01d). Each one chooses the report it prints with.</summary>
public enum PrintDocumentKind
{
    Voucher = 1,
    SaleInvoice = 2,
    PartyLedger = 3,
}

/// <summary>A4 / A5 / B5 sheets, or a thermal receipt roll (80 or 58 mm wide, as long as the document).</summary>
public enum PaperSize
{
    A4 = 1,
    A5 = 2,
    Thermal80 = 3,
    Thermal58 = 4,
    B5 = 5,
}

/// <summary>Which report a document prints with, chosen in its module's settings (module 01d). Missing = the default report.</summary>
public class PrintDocumentSetting : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public PrintDocumentKind Kind { get; set; }
    public Guid? ReportId { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid UpdatedByUserId { get; set; }
}

/// <summary>
/// A report (module 01d report designer): the data it is built on (<see cref="Source"/>: a module's document or report) and
/// its templates (A4, A5, receipt…), as JSON. <see cref="SystemKey"/> marks the default reports every company has; they
/// can be changed, not deleted.
/// </summary>
public class PrintReport : ITenantOwned
{
    public const int MaxName = 60;
    public const int MaxPerCompany = 200;

    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Name { get; set; } = "";
    public string Source { get; set; } = "";
    public string? SystemKey { get; set; }
    public string Design { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid UpdatedByUserId { get; set; }
}

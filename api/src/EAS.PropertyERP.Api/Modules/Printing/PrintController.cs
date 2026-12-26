using EAS.PropertyERP.Api.Filters;
using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Printing;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Printing;
using EAS.PropertyERP.Modules.Printing.Reports;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Printing;

/// <summary>
/// ERP module 01d — reports and printing. The report library and designer, the letterhead, which report each document prints
/// with, and the documents themselves: HTML inside JSON (the browser prints it in its own window; never served as a page of
/// the ERP) or a PDF drawn by headless Chrome.
/// </summary>
[ApiController]
[Route("api/print")]
public sealed class PrintController(PrintSettingsService settings, PrintService print) : ControllerBase
{
    private const string Pdf = "application/pdf";

    // ---- Letterhead ----

    [HttpGet("letterhead")]
    [HasPermission(Permissions.Settings.Manage)]
    public Task<LetterheadItem> Letterhead(CancellationToken ct) => settings.GetLetterheadAsync(ct);

    [HttpPut("letterhead")]
    [HasPermission(Permissions.Settings.Manage)]
    public async Task<LetterheadItem> SaveLetterhead(SaveLetterheadCommand body, CancellationToken ct)
    {
        await settings.SaveLetterheadAsync(body, ct);
        return await settings.GetLetterheadAsync(ct);
    }

    /// <summary>An unsaved letterhead on a blank page, as a PDF (to look at, or to print letters on).</summary>
    [HttpPost("letterhead/pdf")]
    [HasPermission(Permissions.Settings.Manage)]
    public async Task<IActionResult> LetterheadPdf(LetterheadPreviewRequest body, CancellationToken ct)
    {
        var doc = await print.LetterheadAsync(body, true, ct);
        return File(await print.PdfAsync(doc, ct), Pdf, "letterhead.pdf");
    }

    // ---- Report library and designer ----

    [HttpGet("reports")]
    [HasPermission(Permissions.Settings.Manage)]
    public Task<IReadOnlyList<ReportListItem>> Reports(CancellationToken ct) => settings.ListReportsAsync(ct);

    /// <summary>The data sources (modules) with their fields and lists, the company's fields and the date formats.</summary>
    [HttpGet("reports/meta")]
    [HasPermission(Permissions.Settings.Manage)]
    public ReportMeta Meta() => PrintSettingsService.Meta();

    /// <summary>A new report's design: the source's ready report, or one blank template on a paper.</summary>
    [HttpGet("reports/starter")]
    [HasPermission(Permissions.Settings.Manage)]
    public IActionResult Starter([FromQuery] string source, [FromQuery] PaperSize paper = PaperSize.A4,
        [FromQuery] PageOrientation orientation = PageOrientation.Portrait, [FromQuery] bool blank = false)
    {
        if (ReportSources.Get(source) is null || !Enum.IsDefined(paper)) return NotFound();
        var template = ReportStarters.Template(source, paper, Enum.IsDefined(orientation) ? orientation : PageOrientation.Portrait, blank);
        return Ok(template with { IsDefault = true });
    }

    /// <summary>Sample values to design on (the company's own letterhead, made-up document values).</summary>
    [HttpGet("reports/sample")]
    [HasPermission(Permissions.Settings.Manage)]
    public Task<ReportSample> Sample([FromQuery] string source, [FromQuery] SampleSize size = SampleSize.Normal, CancellationToken ct = default) =>
        print.SampleAsync(source, size, ct);

    [HttpGet("reports/{id:guid}")]
    [HasPermission(Permissions.Settings.Manage)]
    public Task<ReportItem> Report(Guid id, CancellationToken ct) => settings.GetReportAsync(id, ct);

    [HttpPost("reports")]
    [HasPermission(Permissions.Settings.Manage)]
    public async Task<ReportItem> CreateReport(SaveReportCommand body, CancellationToken ct) =>
        await settings.GetReportAsync(await settings.CreateReportAsync(body, ct), ct);

    [HttpPut("reports/{id:guid}")]
    [HasPermission(Permissions.Settings.Manage)]
    public async Task<ReportItem> SaveReport(Guid id, SaveReportCommand body, CancellationToken ct)
    {
        await settings.SaveReportAsync(id, body, ct);
        return await settings.GetReportAsync(id, ct);
    }

    [HttpDelete("reports/{id:guid}")]
    [HasPermission(Permissions.Settings.Manage)]
    public async Task<IActionResult> DeleteReport(Guid id, CancellationToken ct)
    {
        await settings.DeleteReportAsync(id, ct);
        return NoContent();
    }

    /// <summary>An unsaved report's template on sample data, as it prints.</summary>
    [HttpPost("reports/preview")]
    [HasPermission(Permissions.Settings.Manage)]
    public Task<PrintedDocument> Preview(ReportPreviewRequest body, CancellationToken ct) => print.PreviewAsync(body, false, ct);

    [HttpPost("reports/preview/pdf")]
    [HasPermission(Permissions.Settings.Manage)]
    public async Task<IActionResult> PreviewPdf(ReportPreviewRequest body, CancellationToken ct)
    {
        var doc = await print.PreviewAsync(body, true, ct);
        return File(await print.PdfAsync(doc, ct), Pdf, $"{doc.FileName}.pdf");
    }

    // ---- Which report each document prints with (set in the module's settings) ----

    [HttpGet("assignments")]
    [HasPermission(Permissions.Settings.Manage)]
    public Task<IReadOnlyList<ReportAssignment>> Assignments(CancellationToken ct) => settings.AssignmentsAsync(ct);

    [HttpPut("assignments/{kind}")]
    [HasPermission(Permissions.Settings.Manage)]
    public async Task<IReadOnlyList<ReportAssignment>> SaveAssignment(PrintDocumentKind kind, SaveAssignmentCommand body, CancellationToken ct)
    {
        await settings.SaveAssignmentAsync(kind, body, ct);
        return await settings.AssignmentsAsync(ct);
    }

    // ---- Documents ----

    [HttpGet("vouchers/options")]
    [RequireModule(ErpModules.Accounts)]
    [HasPermission(Permissions.Vouchers.View)]
    public Task<PrintOptions> VoucherOptions(CancellationToken ct) => print.OptionsAsync(PrintDocumentKind.Voucher, ct);

    [HttpPost("vouchers/{id:guid}")]
    [RequireModule(ErpModules.Accounts)]
    [HasPermission(Permissions.Vouchers.View)]
    public Task<PrintedDocument> Voucher(Guid id, PrintRequest body, CancellationToken ct) => print.VoucherAsync(id, body, false, ct);

    [HttpPost("vouchers/{id:guid}/pdf")]
    [RequireModule(ErpModules.Accounts)]
    [HasPermission(Permissions.Vouchers.View)]
    public async Task<IActionResult> VoucherPdf(Guid id, PrintRequest body, CancellationToken ct) => await PdfFile(await print.VoucherAsync(id, body, true, ct), ct);

    [HttpGet("sales/options")]
    [RequireModule(ErpModules.Sales)]
    [HasPermission(Permissions.Sales.View)]
    public Task<PrintOptions> SaleOptions(CancellationToken ct) => print.OptionsAsync(PrintDocumentKind.SaleInvoice, ct);

    [HttpPost("sales/{id:guid}")]
    [RequireModule(ErpModules.Sales)]
    [HasPermission(Permissions.Sales.View)]
    public Task<PrintedDocument> Sale(Guid id, PrintRequest body, CancellationToken ct) => print.SaleAsync(id, body, false, ct);

    [HttpPost("sales/{id:guid}/pdf")]
    [RequireModule(ErpModules.Sales)]
    [HasPermission(Permissions.Sales.View)]
    public async Task<IActionResult> SalePdf(Guid id, PrintRequest body, CancellationToken ct) => await PdfFile(await print.SaleAsync(id, body, true, ct), ct);

    /// <summary>A product's profile on the letterhead (item master "Product info print").</summary>
    [HttpPost("products/{id:guid}")]
    [RequireModule(ErpModules.Products)]
    [HasPermission(Permissions.Products.View)]
    public Task<PrintedDocument> Product(Guid id, CancellationToken ct) => print.ProductAsync(id, ct);

    [HttpGet("ledger/options")]
    [RequireModule(ErpModules.Accounts)]
    [HasPermission(Permissions.AccountReports.View)]
    public Task<PrintOptions> LedgerOptions(CancellationToken ct) => print.OptionsAsync(PrintDocumentKind.PartyLedger, ct);

    [HttpPost("ledger")]
    [RequireModule(ErpModules.Accounts)]
    [HasPermission(Permissions.AccountReports.View)]
    public Task<PrintedDocument> Ledger(LedgerPrintRequest body, CancellationToken ct) => print.LedgerAsync(body, false, ct);

    [HttpPost("ledger/pdf")]
    [RequireModule(ErpModules.Accounts)]
    [HasPermission(Permissions.AccountReports.View)]
    public async Task<IActionResult> LedgerPdf(LedgerPrintRequest body, CancellationToken ct) => await PdfFile(await print.LedgerAsync(body, true, ct), ct);

    [HttpPut("list-paper")]
    [HasPermission(Permissions.Settings.Manage)]
    public async Task<LetterheadItem> SaveListPaper(SaveListPaperCommand body, CancellationToken ct)
    {
        await settings.SaveListPaperAsync(body, ct);
        return await settings.GetLetterheadAsync(ct);
    }

    // ---- List export (any list's table, as the user sees it) ----
    // No permission of its own: the rows come from the user's own screen, so the file shows nothing they cannot already see.

    [HttpPost("list/pdf")]
    [AllowAnyTenantUser]
    public async Task<IActionResult> ListPdf(ListExportRequest body, CancellationToken ct) => await PdfFile(await print.ListAsync(body, ct), ct);

    [HttpPost("list/excel")]
    [AllowAnyTenantUser]
    public IActionResult ListExcel(ListExportRequest body)
    {
        ListExport.Validate(body, ListExportFormat.Excel);
        var now = print.LocalNow();
        return File(ListExport.Excel(body, now), ListExport.ExcelType, $"{ListExport.FileName(body.Title, now)}.xlsx");
    }

    private async Task<IActionResult> PdfFile(PrintedDocument doc, CancellationToken ct) => File(await print.PdfAsync(doc, ct), Pdf, $"{doc.FileName}.pdf");
}

using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Printing;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Printing;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Printing;

/// <param name="Letterhead">Unsaved letterhead to show; null = the saved one.</param>
/// <param name="Design">Unsaved design to show; null = the saved one.</param>
/// <param name="Blank">Only the letterhead: a blank letterhead to write on.</param>
public sealed record PrintPreviewRequest(
    PrintDocumentKind Kind, SavePrintSettingCommand Settings, SaveLetterheadCommand? Letterhead = null, PrintDesign? Design = null, bool Blank = false);

/// <summary>
/// ERP module 01d — the print engine. A document comes back as HTML inside JSON (the browser prints it in its own window;
/// never served as a page of the ERP) or as a PDF drawn by headless Chrome.
/// </summary>
[ApiController]
[Route("api/print")]
public sealed class PrintController(PrintSettingsService settings, PrintService print) : ControllerBase
{
    private const string Pdf = "application/pdf";

    // ---- Settings ----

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

    /// <summary>The print design (theme, fonts, letterhead layout) and the ready designs it can start from.</summary>
    [HttpGet("design")]
    [HasPermission(Permissions.Settings.Manage)]
    public Task<PrintDesignItem> Design(CancellationToken ct) => settings.GetDesignAsync(ct);

    [HttpPut("design")]
    [HasPermission(Permissions.Settings.Manage)]
    public async Task<PrintDesignItem> SaveDesign(PrintDesign body, CancellationToken ct)
    {
        await settings.SaveDesignAsync(body, ct);
        return await settings.GetDesignAsync(ct);
    }

    [HttpGet("settings")]
    [HasPermission(Permissions.Settings.Manage)]
    public Task<IReadOnlyList<PrintSettingItem>> Settings(CancellationToken ct) => settings.ListAsync(ct);

    [HttpPut("settings/{kind}")]
    [HasPermission(Permissions.Settings.Manage)]
    public async Task<PrintSettingItem> SaveSettings(PrintDocumentKind kind, SavePrintSettingCommand body, CancellationToken ct)
    {
        await settings.SaveAsync(kind, body, ct);
        return await settings.GetAsync(kind, ct);
    }

    /// <summary>Unsaved settings drawn on sample data, for the settings screen.</summary>
    [HttpPost("preview")]
    [HasPermission(Permissions.Settings.Manage)]
    public Task<PrintedDocument> Preview(PrintPreviewRequest body, CancellationToken ct) => print.PreviewAsync(body.Kind, body.Settings, body.Letterhead, false, body.Design, body.Blank, ct);

    [HttpPost("preview/pdf")]
    [HasPermission(Permissions.Settings.Manage)]
    public async Task<IActionResult> PreviewPdf(PrintPreviewRequest body, CancellationToken ct)
    {
        var doc = await print.PreviewAsync(body.Kind, body.Settings, body.Letterhead, true, body.Design, body.Blank, ct);
        return File(await print.PdfAsync(doc, ct), Pdf, $"{doc.FileName}.pdf");
    }

    // ---- Documents ----

    [HttpGet("vouchers/{id:guid}")]
    [RequireModule(ErpModules.Accounts)]
    [HasPermission(Permissions.Vouchers.View)]
    public Task<PrintedDocument> Voucher(Guid id, CancellationToken ct) => print.VoucherAsync(id, false, ct);

    [HttpGet("vouchers/{id:guid}/pdf")]
    [RequireModule(ErpModules.Accounts)]
    [HasPermission(Permissions.Vouchers.View)]
    public async Task<IActionResult> VoucherPdf(Guid id, CancellationToken ct)
    {
        var doc = await print.VoucherAsync(id, true, ct);
        return File(await print.PdfAsync(doc, ct), Pdf, $"{doc.FileName}.pdf");
    }

    [HttpGet("sales/{id:guid}")]
    [RequireModule(ErpModules.Sales)]
    [HasPermission(Permissions.Sales.View)]
    public Task<PrintedDocument> Sale(Guid id, CancellationToken ct) => print.SaleAsync(id, false, ct);

    [HttpGet("sales/{id:guid}/pdf")]
    [RequireModule(ErpModules.Sales)]
    [HasPermission(Permissions.Sales.View)]
    public async Task<IActionResult> SalePdf(Guid id, CancellationToken ct)
    {
        var doc = await print.SaleAsync(id, true, ct);
        return File(await print.PdfAsync(doc, ct), Pdf, $"{doc.FileName}.pdf");
    }
}

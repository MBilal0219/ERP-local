using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Printing;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Printing;
using EAS.PropertyERP.Modules.Printing.Canvas;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Printing;

/// <param name="Letterhead">Unsaved letterhead to show; null = the saved one.</param>
/// <param name="Blank">Only the letterhead: a blank letterhead to write on.</param>
public sealed record CanvasRendered(string Html);

public sealed record PrintPreviewRequest(PrintDocumentKind Kind, SavePrintSettingCommand Settings, SaveLetterheadCommand? Letterhead = null, bool Blank = false);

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

    // ---- Templates (the document designer; each document chooses one) ----

    [HttpGet("templates")]
    [HasPermission(Permissions.Settings.Manage)]
    public Task<IReadOnlyList<PrintTemplateListItem>> Templates(CancellationToken ct) => settings.ListTemplatesAsync(ct);

    /// <summary>The ready designs, and per kind of document the placeholders and lists it offers.</summary>
    [HttpGet("templates/meta")]
    [HasPermission(Permissions.Settings.Manage)]
    public CanvasMeta Meta() => PrintSettingsService.Meta();

    /// <summary>A ready design on a page (Reset, and a format change that starts over).</summary>
    [HttpGet("templates/starters/{key}")]
    [HasPermission(Permissions.Settings.Manage)]
    public IActionResult Starter(string key, [FromQuery] PageFormat format = PageFormat.A4, [FromQuery] PageOrientation orientation = PageOrientation.Portrait,
        [FromQuery] decimal? width = null, [FromQuery] decimal? height = null, [FromQuery] CanvasDocType? doc = null) =>
        CanvasStarters.Exists(key) ? Ok(CanvasStarters.Build(key, format, orientation, width, height, doc)) : NotFound();

    [HttpGet("templates/{id:guid}")]
    [HasPermission(Permissions.Settings.Manage)]
    public Task<PrintTemplateItem> Template(Guid id, CancellationToken ct) => settings.GetTemplateAsync(id, ct);

    [HttpPost("templates")]
    [HasPermission(Permissions.Settings.Manage)]
    public async Task<PrintTemplateItem> CreateTemplate(CreatePrintTemplateCommand body, CancellationToken ct) =>
        await settings.GetTemplateAsync(await settings.CreateTemplateAsync(body, ct), ct);

    [HttpPut("templates/{id:guid}")]
    [HasPermission(Permissions.Settings.Manage)]
    public async Task<PrintTemplateItem> SaveTemplate(Guid id, SavePrintTemplateCommand body, CancellationToken ct)
    {
        await settings.SaveTemplateAsync(id, body, ct);
        return await settings.GetTemplateAsync(id, ct);
    }

    [HttpDelete("templates/{id:guid}")]
    [HasPermission(Permissions.Settings.Manage)]
    public async Task<IActionResult> DeleteTemplate(Guid id, CancellationToken ct)
    {
        await settings.DeleteTemplateAsync(id, ct);
        return NoContent();
    }

    /// <summary>An unsaved design drawn on sample data: the page to edit on, or the document as it prints.</summary>
    [HttpPost("templates/render")]
    [HasPermission(Permissions.Settings.Manage)]
    public async Task<CanvasRendered> Render(CanvasRenderRequest body, CancellationToken ct) => new(await print.RenderTemplateAsync(body, false, ct));

    [HttpPost("templates/render/pdf")]
    [HasPermission(Permissions.Settings.Manage)]
    public async Task<IActionResult> RenderPdf(CanvasRenderRequest body, CancellationToken ct) =>
        File(await print.TemplatePdfAsync(body, ct), Pdf, "sample.pdf");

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
    public Task<PrintedDocument> Preview(PrintPreviewRequest body, CancellationToken ct) => print.PreviewAsync(body.Kind, body.Settings, body.Letterhead, false, body.Blank, ct);

    [HttpPost("preview/pdf")]
    [HasPermission(Permissions.Settings.Manage)]
    public async Task<IActionResult> PreviewPdf(PrintPreviewRequest body, CancellationToken ct)
    {
        var doc = await print.PreviewAsync(body.Kind, body.Settings, body.Letterhead, true, body.Blank, ct);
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

using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Products.Labels;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Products.Labels;

public sealed record SaveLabelTemplateRequest(
    string Name, BarcodeTargetType TargetType, decimal WidthMm, decimal HeightMm, LabelDesign Design, bool IsDefault = false, bool IsActive = true,
    string? StarterKey = null, Guid? PrinterProfileId = null)
{
    public SaveLabelTemplateCommand ToCommand() => new(Name, TargetType, WidthMm, HeightMm, Design, IsDefault, IsActive, StarterKey, PrinterProfileId);
}

public sealed record SavePrinterRequest(
    string Name, Guid? BranchId, PrinterKind Kind, int Dpi, decimal OffsetXMm = 0, decimal OffsetYMm = 0, bool IsDefault = false, bool IsActive = true,
    string? Remarks = null)
{
    public SavePrinterProfileCommand ToCommand() => new(Name, BranchId, Kind, Dpi, OffsetXMm, OffsetYMm, IsDefault, IsActive, Remarks);
}

public sealed class SavePrinterRequestValidator : AbstractValidator<SavePrinterRequest>
{
    public SavePrinterRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Give the printer a name.").MaximumLength(60);
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.Dpi).Must(d => d is 203 or 300 or 600).WithMessage("Resolution is 203, 300 or 600 dpi.");
        RuleFor(x => x.OffsetXMm).InclusiveBetween(-10, 10).WithMessage("The offset is at most 10 mm each way.");
        RuleFor(x => x.OffsetYMm).InclusiveBetween(-10, 10).WithMessage("The offset is at most 10 mm each way.");
        RuleFor(x => x.Remarks).MaximumLength(200);
    }
}

public sealed record LogPrintRequest(Guid TemplateId, Guid? PrinterProfileId, string Source, Guid? SourceId, int Labels, int Items, string? Summary)
{
    public LogPrintCommand ToCommand() => new(TemplateId, PrinterProfileId, Source, SourceId, Labels, Items, Summary);
}

public sealed class LogPrintRequestValidator : AbstractValidator<LogPrintRequest>
{
    public LogPrintRequestValidator()
    {
        RuleFor(x => x.Source).NotEmpty().MaximumLength(20);
        RuleFor(x => x.Labels).GreaterThan(0);
        RuleFor(x => x.Items).GreaterThan(0);
        RuleFor(x => x.Summary).MaximumLength(2000);
    }
}

/// <summary>Shape only; the design rules (sizes, elements inside the label, codes big enough to scan) are LabelRules.</summary>
public sealed class SaveLabelTemplateRequestValidator : AbstractValidator<SaveLabelTemplateRequest>
{
    public SaveLabelTemplateRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(80);
        RuleFor(x => x.TargetType).IsInEnum();
        RuleFor(x => x.Design).NotNull();
        RuleFor(x => x.StarterKey).MaximumLength(40);
    }
}

/// <summary>Label templates and the label designer's preview data (module 06b step 2).</summary>
[ApiController]
[Route("api/labels")]
[RequireModule(ErpModules.Products)]
public sealed class LabelsController(LabelTemplateService templates, LabelDataService data, PrinterProfileService printers, LabelPrintService printing) : ControllerBase
{
    [HttpGet("templates")]
    [HasPermission(Permissions.Barcodes.View, Permissions.Barcodes.Print)]
    public Task<IReadOnlyList<LabelTemplateItem>> List(CancellationToken ct) => templates.ListAsync(ct);

    [HttpGet("templates/{id:guid}")]
    [HasPermission(Permissions.Barcodes.View, Permissions.Barcodes.Print)]
    public Task<LabelTemplateItem> Get(Guid id, CancellationToken ct) => templates.GetAsync(id, ct);

    [HttpPost("templates")]
    [HasPermission(Permissions.Barcodes.Manage)]
    public async Task<IActionResult> Create(SaveLabelTemplateRequest body, CancellationToken ct)
    {
        var id = await templates.CreateAsync(body.ToCommand(), ct);
        return StatusCode(201, await templates.GetAsync(id, ct));
    }

    [HttpPut("templates/{id:guid}")]
    [HasPermission(Permissions.Barcodes.Manage)]
    public async Task<LabelTemplateItem> Update(Guid id, SaveLabelTemplateRequest body, CancellationToken ct)
    {
        await templates.UpdateAsync(id, body.ToCommand(), ct);
        return await templates.GetAsync(id, ct);
    }

    [HttpPost("templates/{id:guid}/duplicate")]
    [HasPermission(Permissions.Barcodes.Manage)]
    public async Task<IActionResult> Duplicate(Guid id, CancellationToken ct) =>
        StatusCode(201, await templates.GetAsync(await templates.DuplicateAsync(id, ct), ct));

    [HttpDelete("templates/{id:guid}")]
    [HasPermission(Permissions.Barcodes.Manage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await templates.DeleteAsync(id, ct);
        return NoContent();
    }

    /// <summary>The built-in designs a new template starts from.</summary>
    [HttpGet("starters")]
    [HasPermission(Permissions.Barcodes.View)]
    public IReadOnlyList<LabelStarter> Starters() => LabelStarters.All;

    /// <summary>What a label prints for an item (and pack); without a variant, any item that has a code. 204 when there are no products.</summary>
    [HttpGet("data")]
    [HasPermission(Permissions.Barcodes.View)]
    public async Task<IActionResult> Data([FromQuery] Guid? variantId, [FromQuery] Guid? productUnitId, CancellationToken ct) =>
        await data.ForVariantAsync(variantId, productUnitId, ct) is { } label ? Ok(label) : NoContent();

    // ---- Step 3: printers and printing ----

    /// <summary>Printers: everyone who prints picks one, so Print is enough to read them.</summary>
    [HttpGet("printers")]
    [HasPermission(Permissions.Barcodes.Print)]
    public Task<IReadOnlyList<PrinterProfileItem>> Printers(CancellationToken ct) => printers.ListAsync(ct);

    [HttpPost("printers")]
    [HasPermission(Permissions.Barcodes.Manage)]
    public async Task<IActionResult> CreatePrinter(SavePrinterRequest body, CancellationToken ct) =>
        StatusCode(201, await printers.GetAsync(await printers.CreateAsync(body.ToCommand(), ct), ct));

    [HttpPut("printers/{id:guid}")]
    [HasPermission(Permissions.Barcodes.Manage)]
    public async Task<PrinterProfileItem> UpdatePrinter(Guid id, SavePrinterRequest body, CancellationToken ct)
    {
        await printers.UpdateAsync(id, body.ToCommand(), ct);
        return await printers.GetAsync(id, ct);
    }

    [HttpDelete("printers/{id:guid}")]
    [HasPermission(Permissions.Barcodes.Manage)]
    public async Task<IActionResult> DeletePrinter(Guid id, CancellationToken ct)
    {
        await printers.DeleteAsync(id, ct);
        return NoContent();
    }

    /// <summary>The lines a print button starts with: source = product, purchase, stock or batch.</summary>
    [HttpGet("print/rows")]
    [HasPermission(Permissions.Barcodes.Print)]
    public Task<PrintRows> PrintRows([FromQuery] string source, [FromQuery] Guid id, CancellationToken ct) => printing.RowsAsync(source, id, ct);

    /// <summary>The label data of many lines at once, in order.</summary>
    [HttpPost("print/data")]
    [HasPermission(Permissions.Barcodes.Print)]
    public Task<IReadOnlyList<LabelData>> PrintData(LabelDataRequest body, CancellationToken ct) => printing.DataAsync(body.Rows ?? [], ct);

    /// <summary>Records a print in the log (after the browser printed).</summary>
    [HttpPost("print/log")]
    [HasPermission(Permissions.Barcodes.Print)]
    public async Task<IActionResult> LogPrint(LogPrintRequest body, CancellationToken ct) =>
        StatusCode(201, new { id = await printing.LogAsync(body.ToCommand(), ct) });

    [HttpGet("print/log")]
    [HasPermission(Permissions.Barcodes.Print)]
    public Task<IReadOnlyList<PrintLogItem>> PrintLog([FromQuery] Guid? sourceId, [FromQuery] int take = 50, CancellationToken ct = default) =>
        printing.LogListAsync(sourceId, take, ct);
}

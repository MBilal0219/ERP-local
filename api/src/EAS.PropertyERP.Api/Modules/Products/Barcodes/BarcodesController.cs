using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Products.Barcodes;
using FluentValidation;
using EAS.PropertyERP.Api.Filters;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Products.Barcodes;

public sealed record AddBarcodeRequest(Guid VariantId, Guid? ProductUnitId = null, string? Code = null, BarcodeSymbology? Symbology = null,
    BarcodeSource Source = BarcodeSource.Manual)
{
    public AddBarcodeCommand ToCommand() => new(VariantId, ProductUnitId, Code, Symbology, string.IsNullOrWhiteSpace(Code) ? BarcodeSource.Generated : Source);
}

public sealed class AddBarcodeRequestValidator : AbstractValidator<AddBarcodeRequest>
{
    public AddBarcodeRequestValidator()
    {
        RuleFor(x => x.Code).MaximumLength(BarcodeRules.MaxLength);
        RuleFor(x => x.Symbology).IsInEnum().When(x => x.Symbology is not null);
        RuleFor(x => x.Source).IsInEnum();
    }
}

public sealed record UpdateBarcodeRequest(bool IsPrimary, bool IsActive);

public sealed record GenerateBarcodesRequest(Guid? ProductId = null);

public sealed record GenerateBarcodesResult(int Made);

public sealed record CompanyLogoItem(string DataUrl, string ContentType, DateTimeOffset UpdatedAt);

/// <summary>ERP module 06b step 1 — codes on items, the scan lookup and the barcode rules.</summary>
[ApiController]
[Route("api/barcodes")]
[RequireModule(ErpModules.Products)]
public sealed class BarcodesController(BarcodeService barcodes, BarcodeSettingsService settings) : ControllerBase
{
    /// <summary>What a scanned or typed code is (a code, or a product / variant SKU), or 404. Every scan in the ERP asks this.</summary>
    [HttpGet("lookup")]
    [HasPermission(Permissions.Products.View)]
    public Task<BarcodeHit> Lookup([FromQuery] string? code, CancellationToken ct) => barcodes.LookupAsync(code, ct);

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.Barcodes.Manage)]
    public Task<BarcodeItem> Update(Guid id, UpdateBarcodeRequest body, CancellationToken ct) => barcodes.UpdateAsync(id, body.IsPrimary, body.IsActive, ct);

    /// <summary>A code for every item without one (or one product's), by the number rule.</summary>
    [HttpPost("generate")]
    [HasPermission(Permissions.Barcodes.Manage)]
    public async Task<GenerateBarcodesResult> Generate(GenerateBarcodesRequest body, CancellationToken ct) =>
        new(await barcodes.GenerateAsync(body.ProductId, ct));

    [HttpGet("settings")]
    [HasPermission(Permissions.Barcodes.View, Permissions.Barcodes.Print)]
    public Task<BarcodeSettingsItem> Settings(CancellationToken ct) => settings.GetAsync(ct);

    [HttpPut("settings")]
    [HasPermission(Permissions.Barcodes.Manage)]
    public Task<BarcodeSettingsItem> SaveSettings(BarcodeSettingsItem body, CancellationToken ct) => settings.SaveAsync(body, ct);

    /// <summary>The next code these rules would make, without saving them.</summary>
    [HttpPost("settings/preview")]
    [HasPermission(Permissions.Barcodes.View)]
    public BarcodeSettingsItem Preview(BarcodeSettingsItem body) => settings.Preview(body);
}

/// <summary>The company logo for QR codes, labels and prints. Every member may read it; changing it is an organization setting.</summary>
[ApiController]
[Route("api/company/logo")]
public sealed class CompanyLogoController(CompanyLogoService logos) : ControllerBase
{
    private const long MaxRequestBytes = 600 * 1024;

    /// <summary>The logo as a data URL (for images, QR centres and prints), or 204 when there is none.</summary>
    [HttpGet]
    [AllowAnyTenantUser]
    public async Task<IActionResult> Get(CancellationToken ct) =>
        await logos.GetAsync(ct) is { } logo
            ? Ok(new CompanyLogoItem($"data:{logo.ContentType};base64,{Convert.ToBase64String(logo.Data)}", logo.ContentType, logo.UpdatedAt))
            : NoContent();

    [HttpPost]
    [HasPermission(Permissions.Settings.Manage)]
    [RequestSizeLimit(MaxRequestBytes)]
    public async Task<IActionResult> Save(IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0) throw ProblemException.BadRequest(BarcodeErrors.LogoInvalid, "Choose the logo picture.");
        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);
        await logos.SaveAsync(buffer.ToArray(), ct);
        return await Get(ct);
    }

    [HttpDelete]
    [HasPermission(Permissions.Settings.Manage)]
    public async Task<IActionResult> Delete(CancellationToken ct)
    {
        await logos.SaveAsync(null, ct);
        return NoContent();
    }
}

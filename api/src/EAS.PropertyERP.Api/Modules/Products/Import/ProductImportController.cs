using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Products;
using EAS.PropertyERP.Modules.Products.Import;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Products.Import;

/// <summary>ERP module 06 step 4 — the first product list from Excel: the template, a preview that saves nothing, and the import.</summary>
[ApiController]
[Route("api/products/import")]
[RequireModule(ErpModules.Products)]
public sealed class ProductImportController(ProductImportService import) : ControllerBase
{
    private const long MaxFileBytes = 5 * 1024 * 1024;

    [HttpGet("template")]
    [HasPermission(Permissions.Products.Manage)]
    public async Task<IActionResult> Template(CancellationToken ct) =>
        File(await import.TemplateAsync(ct), ProductImportService.ContentType, "products-import-template.xlsx");

    [HttpPost("preview")]
    [HasPermission(Permissions.Products.Manage)]
    [RequestSizeLimit(MaxFileBytes + 64 * 1024)]
    public async Task<ImportPreview> Preview(IFormFile? file, CancellationToken ct)
    {
        await using var stream = Open(file);
        return await import.PreviewAsync(stream, ct);
    }

    [HttpPost]
    [HasPermission(Permissions.Products.Manage)]
    [RequestSizeLimit(MaxFileBytes + 64 * 1024)]
    public async Task<ImportResult> Import(IFormFile? file, CancellationToken ct)
    {
        await using var stream = Open(file);
        return await import.ImportAsync(stream, file!.FileName, ct);
    }

    private static Stream Open(IFormFile? file)
    {
        if (file is null || file.Length == 0) throw ProblemException.BadRequest(ProductErrors.ImportFileInvalid, "Choose the Excel file to import.");
        if (file.Length > MaxFileBytes) throw ProblemException.BadRequest(ProductErrors.ImportFileInvalid, "The file is larger than 5 MB.");
        return file.OpenReadStream();
    }
}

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
    string? StarterKey = null)
{
    public SaveLabelTemplateCommand ToCommand() => new(Name, TargetType, WidthMm, HeightMm, Design, IsDefault, IsActive, StarterKey);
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
public sealed class LabelsController(LabelTemplateService templates, LabelDataService data) : ControllerBase
{
    [HttpGet("templates")]
    [HasPermission(Permissions.Barcodes.View)]
    public Task<IReadOnlyList<LabelTemplateItem>> List(CancellationToken ct) => templates.ListAsync(ct);

    [HttpGet("templates/{id:guid}")]
    [HasPermission(Permissions.Barcodes.View)]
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
}

using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Products.Boms;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Products.Boms;

/// <param name="Activate">A new version becomes the one in use (the product's first version always does).</param>
public sealed record SaveBomRequest(
    decimal OutputQty, string? Notes = null, IReadOnlyList<SaveBomLine>? Lines = null, IReadOnlyList<SaveBomLabour>? Labour = null,
    IReadOnlyList<SaveBomOverhead>? Overheads = null, bool Activate = false)
{
    public SaveBomCommand ToCommand() => new(OutputQty, Notes, Lines ?? [], Labour ?? [], Overheads ?? []);
}

public sealed class SaveBomRequestValidator : AbstractValidator<SaveBomRequest>
{
    public SaveBomRequestValidator()
    {
        RuleFor(x => x.OutputQty).GreaterThan(0).WithMessage("Enter how many the BOM makes (above 0).").LessThan(1_000_000_000m);
        RuleFor(x => x.Notes).MaximumLength(1000);
        RuleFor(x => x.Lines).Must(l => l is null || l.Count <= 100).WithMessage("At most 100 materials.");
        RuleFor(x => x.Labour).Must(l => l is null || l.Count <= 50).WithMessage("At most 50 labour rows.");
        RuleFor(x => x.Overheads).Must(l => l is null || l.Count <= 50).WithMessage("At most 50 overheads.");
        RuleForEach(x => x.Lines).ChildRules(l =>
        {
            l.RuleFor(x => x.ComponentId).NotEmpty().WithMessage("Choose each material.");
            l.RuleFor(x => x.ProductUnitId).NotEmpty().WithMessage("Choose each material's unit.");
            l.RuleFor(x => x.Qty).GreaterThan(0).LessThan(1_000_000_000m);
            l.RuleFor(x => x.ScrapQty).GreaterThan(0).LessThan(1_000_000_000m).When(x => x.ScrapQty is not null);
        });
        RuleForEach(x => x.Labour).ChildRules(l =>
        {
            l.RuleFor(x => x.Operation).NotEmpty().WithMessage("Name every labour operation.").MaximumLength(100);
            l.RuleFor(x => x.RateType).IsInEnum();
            l.RuleFor(x => x.Rate).GreaterThanOrEqualTo(0).LessThan(1_000_000_000m);
            l.RuleFor(x => x.Hours).GreaterThan(0).LessThan(1_000_000m).When(x => x.Hours is not null);
        });
        RuleForEach(x => x.Overheads).ChildRules(o =>
        {
            o.RuleFor(x => x.Name).NotEmpty().WithMessage("Name every overhead.").MaximumLength(100);
            o.RuleFor(x => x.Basis).IsInEnum();
            o.RuleFor(x => x.Value).GreaterThanOrEqualTo(0).LessThan(1_000_000_000m);
        });
    }
}

/// <summary>ERP module 06 step 3 — a made product's bill of materials: versions, the one in use, and the standard cost per unit.</summary>
[ApiController]
[Route("api/products/{productId:guid}/boms")]
[RequireModule(ErpModules.Products)]
public sealed class BomsController(BomService boms) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.Products.View)]
    public Task<IReadOnlyList<BomListItem>> List(Guid productId, CancellationToken ct) => boms.ListAsync(productId, ct);

    [HttpGet("{bomId:guid}")]
    [HasPermission(Permissions.Products.View)]
    public Task<BomDetail> Get(Guid productId, Guid bomId, CancellationToken ct) => boms.GetAsync(productId, bomId, ct);

    /// <summary>The cost of the BOM being edited, not saved (the editor's live cost per piece).</summary>
    [HttpPost("preview")]
    [HasPermission(Permissions.Products.Manage)]
    public Task<BomDetail> Preview(Guid productId, SaveBomRequest body, CancellationToken ct) => boms.PreviewAsync(productId, body.ToCommand(), ct);

    [HttpPost]
    [HasPermission(Permissions.Products.Manage)]
    public async Task<IActionResult> Create(Guid productId, SaveBomRequest body, CancellationToken ct) =>
        StatusCode(201, await boms.GetAsync(productId, await boms.CreateAsync(productId, body.ToCommand(), body.Activate, ct), ct));

    [HttpPut("{bomId:guid}")]
    [HasPermission(Permissions.Products.Manage)]
    public async Task<BomDetail> Update(Guid productId, Guid bomId, SaveBomRequest body, CancellationToken ct)
    {
        await boms.UpdateAsync(productId, bomId, body.ToCommand(), ct);
        return await boms.GetAsync(productId, bomId, ct);
    }

    [HttpPost("{bomId:guid}/activate")]
    [HasPermission(Permissions.Products.Manage)]
    public async Task<BomDetail> Activate(Guid productId, Guid bomId, CancellationToken ct)
    {
        await boms.ActivateAsync(productId, bomId, ct);
        return await boms.GetAsync(productId, bomId, ct);
    }

    [HttpDelete("{bomId:guid}")]
    [HasPermission(Permissions.Products.Manage)]
    public async Task<IActionResult> Delete(Guid productId, Guid bomId, CancellationToken ct)
    {
        await boms.DeleteAsync(productId, bomId, ct);
        return NoContent();
    }
}

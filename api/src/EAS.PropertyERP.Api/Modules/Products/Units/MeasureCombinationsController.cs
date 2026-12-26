using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Products.Measurements;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Products.Units;

public sealed record SaveMeasureLevelRequest(string? Caption, Guid? UnitId, decimal? Qty, bool IsRateUnit = false, bool AllowTransaction = true);

public sealed record SaveMeasureCombinationRequest(
    string Name, string Key, string? Description, MeasureMode Mode, IReadOnlyList<SaveMeasureLevelRequest> Levels, bool IsDefault = false, bool IsActive = true)
{
    public SaveMeasureCombinationCommand ToCommand() => new(Name, Key, Description, Mode, IsDefault, IsActive,
        (Levels ?? []).Select(l => new SaveMeasureLevel(l.Caption ?? "", l.UnitId, l.Qty, l.IsRateUnit, l.AllowTransaction)).ToList());
}

public sealed class SaveMeasureCombinationRequestValidator : AbstractValidator<SaveMeasureCombinationRequest>
{
    public SaveMeasureCombinationRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Enter the combination name.").MaximumLength(80);
        RuleFor(x => x.Key).NotEmpty().WithMessage("Enter the combination key.").MaximumLength(40);
        RuleFor(x => x.Description).MaximumLength(200);
        RuleFor(x => x.Levels).NotNull().Must(l => l is { Count: > 0 and <= MeasureCombinationService.MaxLevels }).WithMessage("Add the levels.");
        RuleForEach(x => x.Levels).ChildRules(l => l.RuleFor(x => x.Qty).LessThan(1_000_000_000m));
    }
}

/// <summary>Module 05 — the Measurement Designer: Single / Dual / Structured templates a product picks for its units.</summary>
[ApiController]
[Route("api/products/measurements")]
[RequireModule(ErpModules.Products)]
public sealed class MeasureCombinationsController(MeasureCombinationService combos) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.Products.View)]
    public Task<IReadOnlyList<MeasureCombinationItem>> List(CancellationToken ct) => combos.ListAsync(ct);

    [HttpPost]
    [HasPermission(Permissions.Products.Manage)]
    public async Task<IActionResult> Create(SaveMeasureCombinationRequest body, CancellationToken ct) =>
        StatusCode(201, await combos.GetAsync(await combos.CreateAsync(body.ToCommand(), ct), ct));

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.Products.Manage)]
    public async Task<MeasureCombinationItem> Update(Guid id, SaveMeasureCombinationRequest body, CancellationToken ct)
    {
        await combos.UpdateAsync(id, body.ToCommand(), ct);
        return await combos.GetAsync(id, ct);
    }

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.Products.Manage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await combos.DeleteAsync(id, ct);
        return NoContent();
    }
}

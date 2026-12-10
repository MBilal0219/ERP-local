using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Products.Units;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Products.Units;

public sealed record SaveUnitRequest(
    UnitGroup Group, string Name, string Code, decimal DefQty, Guid? DefUnitId, bool AllowItemOverride = true, bool AllowLineOverride = true,
    int? SortOrder = null, bool IsActive = true)
{
    public SaveUnitCommand ToCommand() => new(Group, Name, Code, DefQty, DefUnitId, AllowItemOverride, AllowLineOverride, SortOrder, IsActive);
}

public sealed class SaveUnitRequestValidator : AbstractValidator<SaveUnitRequest>
{
    public SaveUnitRequestValidator()
    {
        RuleFor(x => x.Group).IsInEnum().WithMessage("Choose the unit group.");
        RuleFor(x => x.Name).NotEmpty().WithMessage("Enter the unit name.").MaximumLength(60);
        RuleFor(x => x.Code).NotEmpty().WithMessage("Enter the short name.").MaximumLength(20);
        RuleFor(x => x.DefQty).GreaterThanOrEqualTo(0).LessThan(1_000_000_000m);
        RuleFor(x => x.SortOrder).InclusiveBetween(0, 10_000).When(x => x.SortOrder is not null);
    }
}

/// <summary>ERP module 05 — units of measure (weight, volume, length, count) and how they convert.</summary>
[ApiController]
[Route("api/products/units")]
[RequireModule(ErpModules.Products)]
public sealed class UnitsController(UnitService units) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.Products.View)]
    public Task<IReadOnlyList<UnitItem>> List(CancellationToken ct) => units.ListAsync(ct);

    [HttpPost]
    [HasPermission(Permissions.Products.Manage)]
    public async Task<IActionResult> Create(SaveUnitRequest body, CancellationToken ct) =>
        StatusCode(201, await units.GetAsync(await units.CreateAsync(body.ToCommand(), ct), ct));

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.Products.Manage)]
    public async Task<UnitItem> Update(Guid id, SaveUnitRequest body, CancellationToken ct)
    {
        await units.UpdateAsync(id, body.ToCommand(), ct);
        return await units.GetAsync(id, ct);
    }

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.Products.Manage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await units.DeleteAsync(id, ct);
        return NoContent();
    }
}

using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Properties;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Properties;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Controllers.Tenant;

public sealed record SavePlazaRequest(string Name, string? Code, string? Address, string? City, int? Floors, string? Notes)
{
    public SavePlazaCommand ToCommand() => new(Name, Code, Address, City, Floors, Notes);
}

public sealed record SaveUnitRequest(
    string UnitNo, string? Floor, UnitType Type, UnitStatus Status, decimal? AreaSqFt, decimal? MonthlyRent, decimal? SalePrice,
    string? OccupantName, string? Notes)
{
    public SaveUnitCommand ToCommand() => new(UnitNo, Floor, Type, Status, AreaSqFt, MonthlyRent, SalePrice, OccupantName, Notes);
}

public sealed class SavePlazaRequestValidator : AbstractValidator<SavePlazaRequest>
{
    public SavePlazaRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Enter the plaza name.").MaximumLength(200);
        RuleFor(x => x.Code).MaximumLength(50);
        RuleFor(x => x.Address).MaximumLength(500);
        RuleFor(x => x.City).MaximumLength(100);
        RuleFor(x => x.Floors).InclusiveBetween(1, 200).When(x => x.Floors.HasValue);
        RuleFor(x => x.Notes).MaximumLength(2000);
    }
}

public sealed class SaveUnitRequestValidator : AbstractValidator<SaveUnitRequest>
{
    public SaveUnitRequestValidator()
    {
        RuleFor(x => x.UnitNo).NotEmpty().WithMessage("Enter the shop / unit number.").MaximumLength(50);
        RuleFor(x => x.Floor).MaximumLength(50);
        RuleFor(x => x.Type).IsInEnum().WithMessage("Choose a type.");
        RuleFor(x => x.Status).IsInEnum().WithMessage("Choose a status.");
        RuleFor(x => x.AreaSqFt).GreaterThan(0).When(x => x.AreaSqFt.HasValue);
        RuleFor(x => x.MonthlyRent).GreaterThanOrEqualTo(0).When(x => x.MonthlyRent.HasValue);
        RuleFor(x => x.SalePrice).GreaterThanOrEqualTo(0).When(x => x.SalePrice.HasValue);
        RuleFor(x => x.OccupantName).MaximumLength(200);
        RuleFor(x => x.Notes).MaximumLength(2000);
    }
}

/// <summary>M04 — plazas and their shops / units of the current tenant.</summary>
[ApiController]
[Route("api")]
[RequireModule(ErpModules.Property)]
public sealed class PlazasController(PropertyService properties) : ControllerBase
{
    [HttpGet("plazas")]
    [HasPermission(Permissions.Plazas.View)]
    public Task<IReadOnlyList<PlazaItem>> List(CancellationToken ct) => properties.ListPlazasAsync(ct);

    [HttpGet("plazas/summary")]
    [HasPermission(Permissions.Plazas.View)]
    public Task<PropertySummary> Summary(CancellationToken ct) => properties.SummaryAsync(ct);

    [HttpPost("plazas")]
    [HasPermission(Permissions.Plazas.Manage)]
    public async Task<IActionResult> Create(SavePlazaRequest body, CancellationToken ct) =>
        StatusCode(201, await properties.GetPlazaAsync(await properties.CreatePlazaAsync(body.ToCommand(), ct), ct));

    [HttpGet("plazas/{id:guid}")]
    [HasPermission(Permissions.Plazas.View)]
    public Task<PlazaItem> Get(Guid id, CancellationToken ct) => properties.GetPlazaAsync(id, ct);

    [HttpPut("plazas/{id:guid}")]
    [HasPermission(Permissions.Plazas.Manage)]
    public async Task<PlazaItem> Update(Guid id, SavePlazaRequest body, CancellationToken ct)
    {
        await properties.UpdatePlazaAsync(id, body.ToCommand(), ct);
        return await properties.GetPlazaAsync(id, ct);
    }

    [HttpDelete("plazas/{id:guid}")]
    [HasPermission(Permissions.Plazas.Manage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await properties.DeletePlazaAsync(id, ct);
        return NoContent();
    }

    [HttpGet("plazas/{id:guid}/units")]
    [HasPermission(Permissions.Plazas.View)]
    public Task<IReadOnlyList<UnitItem>> Units(Guid id, CancellationToken ct) => properties.ListUnitsAsync(id, ct);

    [HttpPost("plazas/{id:guid}/units")]
    [HasPermission(Permissions.Plazas.Manage)]
    public async Task<IActionResult> CreateUnit(Guid id, SaveUnitRequest body, CancellationToken ct) =>
        StatusCode(201, await properties.GetUnitAsync(await properties.CreateUnitAsync(id, body.ToCommand(), ct), ct));

    [HttpGet("units/{id:guid}")]
    [HasPermission(Permissions.Plazas.View)]
    public Task<UnitItem> GetUnit(Guid id, CancellationToken ct) => properties.GetUnitAsync(id, ct);

    [HttpPut("units/{id:guid}")]
    [HasPermission(Permissions.Plazas.Manage)]
    public async Task<UnitItem> UpdateUnit(Guid id, SaveUnitRequest body, CancellationToken ct)
    {
        await properties.UpdateUnitAsync(id, body.ToCommand(), ct);
        return await properties.GetUnitAsync(id, ct);
    }

    [HttpDelete("units/{id:guid}")]
    [HasPermission(Permissions.Plazas.Manage)]
    public async Task<IActionResult> DeleteUnit(Guid id, CancellationToken ct)
    {
        await properties.DeleteUnitAsync(id, ct);
        return NoContent();
    }
}

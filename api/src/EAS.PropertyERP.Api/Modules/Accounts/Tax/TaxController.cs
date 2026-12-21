using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Accounts.Tax;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Accounts.Tax;

public sealed record SetTaxEnabledRequest(bool Enabled);

public sealed record AddTaxRateRequest(decimal Percent, DateOnly EffectiveFrom, string? Notes = null);

public sealed class AddTaxRateRequestValidator : AbstractValidator<AddTaxRateRequest>
{
    public AddTaxRateRequestValidator()
    {
        RuleFor(x => x.Percent).InclusiveBetween(0, 100);
        RuleFor(x => x.Notes).MaximumLength(300);
    }
}

/// <summary>Sales tax: on or off, and the rate by date (old rates stay on record).</summary>
[ApiController]
[Route("api/accounts/tax")]
[RequireModule(ErpModules.Accounts)]
public sealed class TaxController(TaxService tax) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.Accounts.View)]
    public Task<TaxSettingsItem> Get(CancellationToken ct) => tax.GetAsync(ct);

    [HttpPut]
    [HasPermission(Permissions.Accounts.Manage)]
    public Task<TaxSettingsItem> SetEnabled(SetTaxEnabledRequest body, CancellationToken ct) => tax.SetEnabledAsync(body.Enabled, ct);

    [HttpPost("rates")]
    [HasPermission(Permissions.Accounts.Manage)]
    public Task<TaxSettingsItem> AddRate(AddTaxRateRequest body, CancellationToken ct) =>
        tax.AddRateAsync(new AddTaxRateCommand(body.Percent, body.EffectiveFrom, body.Notes), ct);

    [HttpDelete("rates/{id:guid}")]
    [HasPermission(Permissions.Accounts.Manage)]
    public Task<TaxSettingsItem> DeleteRate(Guid id, CancellationToken ct) => tax.DeleteRateAsync(id, ct);
}

using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Sales.PricePolicy;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Sales;

public sealed record SavePricePolicyRequest(Guid PartyId, DateOnly EffectiveDate, string? Remarks, IReadOnlyList<SavePricePolicyRate>? Rates)
{
    public SavePricePolicyCommand ToCommand() => new(PartyId, EffectiveDate, Remarks, Rates ?? []);
}

public sealed class SavePricePolicyRequestValidator : AbstractValidator<SavePricePolicyRequest>
{
    public SavePricePolicyRequestValidator()
    {
        RuleFor(x => x.PartyId).NotEmpty().WithMessage("Choose the customer.");
        RuleFor(x => x.Remarks).MaximumLength(200);
    }
}

/// <summary>Customer price policies: dated item rates per customer, used by the sale form.</summary>
[ApiController]
[Route("api/sales/price-policy")]
[RequireModule(ErpModules.Sales)]
public sealed class PricePolicyController(PricePolicyService policies) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.Sales.View)]
    public Task<IReadOnlyList<PricePolicyVersionItem>> List([FromQuery] Guid partyId, CancellationToken ct) => policies.ListAsync(partyId, ct);

    /// <summary>The version in force for a customer on a date, for the sale form.</summary>
    [HttpGet("lookup")]
    [HasPermission(Permissions.Sales.View)]
    public Task<PricePolicyLookup> Lookup([FromQuery] Guid partyId, [FromQuery] DateOnly date, CancellationToken ct) => policies.LookupAsync(partyId, date, ct);

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.Sales.View)]
    public Task<PricePolicyDetail> Get(Guid id, CancellationToken ct) => policies.GetAsync(id, ct);

    /// <summary>Rates are company policy: Settings.Manage, as the sales rules.</summary>
    [HttpPost]
    [HasPermission(Permissions.Settings.Manage)]
    public async Task<IActionResult> Create(SavePricePolicyRequest body, CancellationToken ct)
    {
        var id = await policies.CreateAsync(body.ToCommand(), ct);
        return CreatedAtAction(nameof(Get), new { id }, await policies.GetAsync(id, ct));
    }

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.Settings.Manage)]
    public async Task<PricePolicyDetail> Update(Guid id, SavePricePolicyRequest body, CancellationToken ct)
    {
        await policies.UpdateAsync(id, body.ToCommand(), ct);
        return await policies.GetAsync(id, ct);
    }

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.Settings.Manage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await policies.DeleteAsync(id, ct);
        return NoContent();
    }
}

using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Products.Variants;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Products.Catalog;

public sealed record SaveVariantValueRequest(Guid? Id, string Value, string? Code = null, bool IsActive = true);

public sealed record SaveVariantAttributeRequest(string Name, IReadOnlyList<SaveVariantValueRequest>? Values = null, int? SortOrder = null, bool IsActive = true)
{
    public SaveVariantAttributeCommand ToCommand() =>
        new(Name, SortOrder, IsActive, (Values ?? []).Select(v => new SaveVariantValue(v.Id, v.Value, v.Code, v.IsActive)).ToList());
}

public sealed class SaveVariantAttributeRequestValidator : AbstractValidator<SaveVariantAttributeRequest>
{
    public SaveVariantAttributeRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Enter the attribute name, e.g. Colour or Size.").MaximumLength(60);
        RuleFor(x => x.SortOrder).InclusiveBetween(0, 10_000).When(x => x.SortOrder is not null);
        RuleFor(x => x.Values).Must(v => v is null || v.Count <= VariantAttributeService.MaxValues)
            .WithMessage($"An attribute can have at most {VariantAttributeService.MaxValues} values.");
        RuleForEach(x => x.Values).ChildRules(v =>
        {
            v.RuleFor(x => x.Value).NotEmpty().WithMessage("A value cannot be empty.").MaximumLength(60);
            v.RuleFor(x => x.Code).MaximumLength(10);
        });
    }
}

/// <summary>ERP module 06 — the company's variant attributes (Colour, Size, Finish) and their values.</summary>
[ApiController]
[Route("api/products/variant-attributes")]
[RequireModule(ErpModules.Products)]
public sealed class VariantAttributesController(VariantAttributeService attributes) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.Products.View)]
    public Task<IReadOnlyList<VariantAttributeItem>> List(CancellationToken ct) => attributes.ListAsync(ct);

    [HttpPost]
    [HasPermission(Permissions.Products.Manage)]
    public async Task<IActionResult> Create(SaveVariantAttributeRequest body, CancellationToken ct) =>
        StatusCode(201, await attributes.GetAsync(await attributes.CreateAsync(body.ToCommand(), ct), ct));

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.Products.Manage)]
    public async Task<VariantAttributeItem> Update(Guid id, SaveVariantAttributeRequest body, CancellationToken ct)
    {
        await attributes.UpdateAsync(id, body.ToCommand(), ct);
        return await attributes.GetAsync(id, ct);
    }

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.Products.Manage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await attributes.DeleteAsync(id, ct);
        return NoContent();
    }
}

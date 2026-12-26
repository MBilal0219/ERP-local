using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Core.Stock;
using EAS.PropertyERP.Modules.Stock.Stores;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Stock;

public sealed record SaveStoreRequest(Guid? BranchId, string Name, StoreKind Kind, int? SortOrder = null, bool IsActive = true, IReadOnlyList<Guid>? UserIds = null)
{
    public SaveStoreCommand ToCommand() => new(BranchId, Name, Kind, SortOrder, IsActive, UserIds);
}

public sealed class SaveStoreRequestValidator : AbstractValidator<SaveStoreRequest>
{
    public SaveStoreRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Enter the store name.").MaximumLength(100);
        RuleFor(x => x.Kind).IsInEnum().WithMessage("Choose what the store holds.");
        RuleFor(x => x.SortOrder).InclusiveBetween(0, 10_000).When(x => x.SortOrder is not null);
        RuleFor(x => x.UserIds!.Count).LessThanOrEqualTo(500).When(x => x.UserIds is not null);
    }
}

/// <summary>ERP module 07 step 1 — stores of each branch.</summary>
[ApiController]
[Route("api/stock/stores")]
[RequireModule(ErpModules.Stock)]
public sealed class StoresController(StoreService stores) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.Stock.View)]
    public Task<IReadOnlyList<StoreItem>> List(CancellationToken ct) => stores.ListAsync(ct);

    /// <summary>Who can be made a store's user.</summary>
    [HttpGet("users")]
    [HasPermission(Permissions.Stock.Manage)]
    public Task<IReadOnlyList<StoreUserOption>> Users(CancellationToken ct) => stores.UserOptionsAsync(ct);

    [HttpPost]
    [HasPermission(Permissions.Stock.Manage)]
    public async Task<IActionResult> Create(SaveStoreRequest body, CancellationToken ct) =>
        StatusCode(201, await stores.GetAsync(await stores.CreateAsync(body.ToCommand(), ct), ct));

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.Stock.Manage)]
    public async Task<StoreItem> Update(Guid id, SaveStoreRequest body, CancellationToken ct)
    {
        await stores.UpdateAsync(id, body.ToCommand(), ct);
        return await stores.GetAsync(id, ct);
    }

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.Stock.Manage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await stores.DeleteAsync(id, ct);
        return NoContent();
    }
}

using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Purchasing;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Purchasing;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Purchasing;

public sealed record PurchaseOrderLineRequest(Guid ProductId, Guid ProductUnitId, decimal Qty, decimal Rate, Guid? VariantId = null, string? Notes = null);

public sealed record SavePurchaseOrderRequest(
    Guid VendorPartyId, Guid StoreId, DateOnly Date, DateOnly? ExpectedDate, string? Notes, IReadOnlyList<PurchaseOrderLineRequest> Lines)
{
    public SavePurchaseOrderCommand ToCommand() => new(VendorPartyId, StoreId, Date, ExpectedDate, Notes,
        Lines.Select(l => new PurchaseOrderLineInput(l.ProductId, l.ProductUnitId, l.Qty, l.Rate, l.VariantId, l.Notes)).ToList());
}

public sealed class SavePurchaseOrderRequestValidator : AbstractValidator<SavePurchaseOrderRequest>
{
    public SavePurchaseOrderRequestValidator()
    {
        RuleFor(x => x.VendorPartyId).NotEmpty().WithMessage("Choose the vendor.");
        RuleFor(x => x.StoreId).NotEmpty().WithMessage("Choose the store it is delivered to.");
        RuleFor(x => x.Date).NotEmpty().WithMessage("Enter the date.");
        RuleFor(x => x.Notes).MaximumLength(500);
        RuleFor(x => x.Lines).NotEmpty().WithMessage("Add at least one product.")
            .Must(l => l is null || l.Count <= PurchaseOrderService.MaxLines).WithMessage($"At most {PurchaseOrderService.MaxLines} lines.");
        RuleForEach(x => x.Lines).ChildRules(l =>
        {
            l.RuleFor(x => x.ProductId).NotEmpty().WithMessage("Choose a product on every line.");
            l.RuleFor(x => x.ProductUnitId).NotEmpty().WithMessage("Choose a unit on every line.");
            l.RuleFor(x => x.Qty).GreaterThan(0).WithMessage("Every line needs a quantity above 0.").LessThanOrEqualTo(999_999_999m);
            l.RuleFor(x => x.Rate).InclusiveBetween(0, 999_999_999m);
            l.RuleFor(x => x.Notes).MaximumLength(300);
        });
    }
}

/// <summary>ERP module 08 — purchase orders: what was ordered from a vendor; GRNs receive against them.</summary>
[ApiController]
[Route("api/purchasing/orders")]
[RequireModule(ErpModules.Purchasing)]
public sealed class PurchaseOrdersController(PurchaseOrderService orders) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.Purchases.View)]
    public Task<IReadOnlyList<PurchaseOrderListItem>> List([FromQuery] PurchaseOrderStatus? status, [FromQuery] Guid? vendorId, CancellationToken ct) =>
        orders.ListAsync(status, vendorId, ct);

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.Purchases.View)]
    public Task<PurchaseOrderDetail> Get(Guid id, CancellationToken ct) => orders.GetAsync(id, ct);

    [HttpPost]
    [HasPermission(Permissions.Purchases.Manage)]
    public async Task<IActionResult> Create(SavePurchaseOrderRequest body, CancellationToken ct) =>
        StatusCode(201, await orders.GetAsync(await orders.CreateAsync(body.ToCommand(), ct), ct));

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.Purchases.Manage)]
    public async Task<PurchaseOrderDetail> Update(Guid id, SavePurchaseOrderRequest body, CancellationToken ct)
    {
        await orders.UpdateAsync(id, body.ToCommand(), ct);
        return await orders.GetAsync(id, ct);
    }

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.Purchases.Manage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await orders.DeleteAsync(id, ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/close")]
    [HasPermission(Permissions.Purchases.Manage)]
    public async Task<PurchaseOrderDetail> Close(Guid id, CancellationToken ct)
    {
        await orders.SetClosedAsync(id, true, ct);
        return await orders.GetAsync(id, ct);
    }

    [HttpPost("{id:guid}/reopen")]
    [HasPermission(Permissions.Purchases.Manage)]
    public async Task<PurchaseOrderDetail> Reopen(Guid id, CancellationToken ct)
    {
        await orders.SetClosedAsync(id, false, ct);
        return await orders.GetAsync(id, ct);
    }
}

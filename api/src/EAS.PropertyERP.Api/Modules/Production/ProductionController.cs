using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Production;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Production;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Production;

public sealed record SaveProductionOrderRequest(
    Guid ProductId, decimal PlannedQty, DateOnly Date, Guid RawStoreId, Guid FinishedStoreId, Guid? ContractorPartyId, string? Notes)
{
    public SaveProductionOrderCommand ToCommand() => new(ProductId, PlannedQty, Date, RawStoreId, FinishedStoreId, ContractorPartyId, Notes);
}

public sealed record IssueMaterialRequest(DateOnly Date, IReadOnlyList<IssueLineInput> Lines);

public sealed record FinishProductionRequest(DateOnly Date, decimal GoodQty, decimal RejectedQty, decimal LabourCost, IReadOnlyList<ScrapInput>? Scrap, Guid? VariantId);

public sealed record CancelProductionRequest(DateOnly Date, string Reason);

public sealed class SaveProductionOrderRequestValidator : AbstractValidator<SaveProductionOrderRequest>
{
    public SaveProductionOrderRequestValidator()
    {
        RuleFor(x => x.ProductId).NotEmpty().WithMessage("Choose the product to make.");
        RuleFor(x => x.PlannedQty).GreaterThan(0).WithMessage("Enter how many to make (above 0).").LessThanOrEqualTo(999_999_999m);
        RuleFor(x => x.Date).NotEmpty().WithMessage("Enter the date.");
        RuleFor(x => x.RawStoreId).NotEmpty().WithMessage("Choose the store materials come from.");
        RuleFor(x => x.FinishedStoreId).NotEmpty().WithMessage("Choose the store finished goods go into.");
        RuleFor(x => x.Notes).MaximumLength(500);
    }
}

public sealed class IssueMaterialRequestValidator : AbstractValidator<IssueMaterialRequest>
{
    public IssueMaterialRequestValidator()
    {
        RuleFor(x => x.Date).NotEmpty().WithMessage("Enter the issue date.");
        RuleFor(x => x.Lines).NotEmpty().WithMessage("Enter how much of at least one material to issue.").Must(l => l is null || l.Count <= 200);
        RuleForEach(x => x.Lines).ChildRules(l =>
        {
            l.RuleFor(x => x.ProductId).NotEmpty();
            l.RuleFor(x => x.Qty).InclusiveBetween(0, 999_999_999m);
        });
    }
}

public sealed class FinishProductionRequestValidator : AbstractValidator<FinishProductionRequest>
{
    public FinishProductionRequestValidator()
    {
        RuleFor(x => x.Date).NotEmpty().WithMessage("Enter the date the goods came in.");
        RuleFor(x => x.GoodQty).GreaterThan(0).WithMessage("Enter how many good pieces were made (above 0).").LessThanOrEqualTo(999_999_999m);
        RuleFor(x => x.RejectedQty).InclusiveBetween(0, 999_999_999m);
        RuleFor(x => x.LabourCost).InclusiveBetween(0, 999_999_999m);
        RuleFor(x => x.Scrap).Must(s => s is null || s.Count <= 50);
        RuleForEach(x => x.Scrap).ChildRules(s =>
        {
            s.RuleFor(x => x.ProductId).NotEmpty();
            s.RuleFor(x => x.Qty).InclusiveBetween(0, 999_999_999m);
        });
    }
}

public sealed class CancelProductionRequestValidator : AbstractValidator<CancelProductionRequest>
{
    public CancelProductionRequestValidator()
    {
        RuleFor(x => x.Date).NotEmpty().WithMessage("Enter the cancel date.");
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Say why it is cancelled.").MaximumLength(300);
    }
}

/// <summary>ERP module 09 — production orders: plan → issue material → finish → (cancel).</summary>
[ApiController]
[Route("api/production")]
[RequireModule(ErpModules.Production)]
public sealed class ProductionController(ProductionService production) : ControllerBase
{
    /// <summary>Products that can be made (they have an active BOM).</summary>
    [HttpGet("makeable")]
    [HasPermission(Permissions.Production.View)]
    public Task<IReadOnlyList<MakeableProduct>> Makeable(CancellationToken ct) => production.MakeableAsync(ct);

    /// <summary>What making a quantity takes: the BOM's materials with stock in the raw store, scrap, labour and standard cost. Writes nothing.</summary>
    [HttpGet("plan")]
    [HasPermission(Permissions.Production.View)]
    public Task<ProductionPlan> Plan([FromQuery] Guid productId, [FromQuery] decimal qty, [FromQuery] Guid? rawStoreId, CancellationToken ct) =>
        production.PlanAsync(productId, qty, rawStoreId, ct);

    [HttpGet("orders")]
    [HasPermission(Permissions.Production.View)]
    public Task<IReadOnlyList<ProductionListItem>> List([FromQuery] ProductionStatus? status, CancellationToken ct) => production.ListAsync(status, ct);

    [HttpGet("orders/{id:guid}")]
    [HasPermission(Permissions.Production.View)]
    public Task<ProductionDetail> Get(Guid id, CancellationToken ct) => production.GetAsync(id, ct);

    [HttpPost("orders")]
    [HasPermission(Permissions.Production.Manage)]
    public async Task<IActionResult> Create(SaveProductionOrderRequest body, CancellationToken ct)
    {
        var id = await production.CreateAsync(body.ToCommand(), ct);
        return StatusCode(201, await production.GetAsync(id, ct));
    }

    [HttpPut("orders/{id:guid}")]
    [HasPermission(Permissions.Production.Manage)]
    public async Task<ProductionDetail> Update(Guid id, SaveProductionOrderRequest body, CancellationToken ct)
    {
        await production.UpdateAsync(id, body.ToCommand(), ct);
        return await production.GetAsync(id, ct);
    }

    [HttpDelete("orders/{id:guid}")]
    [HasPermission(Permissions.Production.Manage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await production.DeleteAsync(id, ct);
        return NoContent();
    }

    [HttpPost("orders/{id:guid}/issue")]
    [HasPermission(Permissions.Production.Post)]
    public async Task<ProductionDetail> Issue(Guid id, IssueMaterialRequest body, CancellationToken ct)
    {
        await production.IssueAsync(id, new IssueMaterialCommand(body.Date, body.Lines), ct);
        return await production.GetAsync(id, ct);
    }

    [HttpPost("orders/{id:guid}/finish")]
    [HasPermission(Permissions.Production.Post)]
    public async Task<ProductionDetail> Finish(Guid id, FinishProductionRequest body, CancellationToken ct)
    {
        await production.FinishAsync(id, new FinishProductionCommand(body.Date, body.GoodQty, body.RejectedQty, body.LabourCost, body.Scrap ?? [], body.VariantId), ct);
        return await production.GetAsync(id, ct);
    }

    [HttpPost("orders/{id:guid}/cancel")]
    [HasPermission(Permissions.Production.Post)]
    public async Task<ProductionDetail> Cancel(Guid id, CancelProductionRequest body, CancellationToken ct)
    {
        await production.CancelAsync(id, body.Date, body.Reason, ct);
        return await production.GetAsync(id, ct);
    }
}

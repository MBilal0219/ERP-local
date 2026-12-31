using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Modules.Accounts;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Purchasing;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Purchasing;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Purchasing;

public sealed record PurchaseLineRequest(
    Guid ProductId, Guid ProductUnitId, decimal Qty, decimal Rate, decimal? DiscountPercent = null, decimal? DiscountAmount = null,
    string? BatchNo = null, string? WeightSlipNo = null, string? Notes = null, Guid? VariantId = null, DateOnly? Expiry = null, DateOnly? MfgDate = null,
    Guid? OrderLineId = null, Guid? GrnLineId = null, Guid? ReturnOfLineId = null)
{
    public PurchaseLineInput ToInput() => new(ProductId, ProductUnitId, Qty, Rate, DiscountPercent, DiscountAmount, BatchNo, WeightSlipNo, Notes, VariantId, Expiry, MfgDate,
        OrderLineId, GrnLineId, ReturnOfLineId);
}

public sealed record SavePurchaseRequest(
    Guid VendorPartyId, Guid StoreId, DateOnly Date, string? VendorBillNo, DateOnly? DueDate, string? BiltyNo, string? VehicleNo, string? Notes,
    decimal Discount, decimal Freight, decimal OtherCharges, LandedCostBasis LandedBasis, decimal PaidAmount, Guid? PaidFromAccountId,
    IReadOnlyList<PurchaseLineRequest> Lines, PurchaseKind Kind = PurchaseKind.Direct, string? GatePassNo = null, string? DriverName = null,
    string? Transporter = null)
{
    public SavePurchaseCommand ToCommand() => new(VendorPartyId, StoreId, Date, VendorBillNo, DueDate, BiltyNo, VehicleNo, Notes, Discount, Freight,
        OtherCharges, LandedBasis, PaidAmount, PaidFromAccountId, Lines.Select(l => l.ToInput()).ToList(), Kind, GatePassNo, DriverName, Transporter);
}

public sealed record CancelPurchaseRequest(DateOnly Date, string Reason);

/// <param name="Qty">The true weight in the line's unit.</param>
public sealed record ReweighRequest(decimal Qty, string? Reason);

public sealed class PurchaseLineRequestValidator : AbstractValidator<PurchaseLineRequest>
{
    public PurchaseLineRequestValidator()
    {
        // A bill line takes product, unit and qty from its GRN line; a return line its product and unit from the line it sends back.
        RuleFor(x => x.ProductId).NotEmpty().WithMessage("Choose a product on every line.").When(x => x.GrnLineId is null && x.ReturnOfLineId is null);
        RuleFor(x => x.ProductUnitId).NotEmpty().WithMessage("Choose a unit on every line.").When(x => x.GrnLineId is null && x.ReturnOfLineId is null);
        RuleFor(x => x.Qty).GreaterThan(0).WithMessage("Every line needs a quantity above 0.").LessThanOrEqualTo(999_999_999m).When(x => x.GrnLineId is null);
        RuleFor(x => x.Rate).InclusiveBetween(0, 999_999_999m);
        RuleFor(x => x.DiscountPercent).InclusiveBetween(0, 100).When(x => x.DiscountPercent is not null);
        RuleFor(x => x.DiscountAmount).InclusiveBetween(0, 999_999_999m).When(x => x.DiscountAmount is not null);
        RuleFor(x => x.BatchNo).MaximumLength(60);
        RuleFor(x => x.WeightSlipNo).MaximumLength(60);
        RuleFor(x => x.Notes).MaximumLength(300);
    }
}

public sealed class SavePurchaseRequestValidator : AbstractValidator<SavePurchaseRequest>
{
    public SavePurchaseRequestValidator()
    {
        RuleFor(x => x.VendorPartyId).NotEmpty().WithMessage("Choose the vendor.");
        RuleFor(x => x.StoreId).NotEmpty().WithMessage("Choose the store it goes into.");
        RuleFor(x => x.Date).NotEmpty().WithMessage("Enter the date.");
        RuleFor(x => x.VendorBillNo).MaximumLength(60);
        RuleFor(x => x.BiltyNo).MaximumLength(60);
        RuleFor(x => x.VehicleNo).MaximumLength(30);
        RuleFor(x => x.GatePassNo).MaximumLength(40);
        RuleFor(x => x.DriverName).MaximumLength(80);
        RuleFor(x => x.Transporter).MaximumLength(80);
        RuleFor(x => x.Notes).MaximumLength(500);
        RuleFor(x => x.Discount).InclusiveBetween(0, 999_999_999m);
        RuleFor(x => x.Freight).InclusiveBetween(0, 999_999_999m);
        RuleFor(x => x.OtherCharges).InclusiveBetween(0, 999_999_999m);
        RuleFor(x => x.PaidAmount).InclusiveBetween(0, 999_999_999m);
        RuleFor(x => x.LandedBasis).IsInEnum();
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.Lines).NotEmpty().WithMessage("Add at least one product.")
            .Must(l => l is null || l.Count <= PurchaseService.MaxLines).WithMessage($"At most {PurchaseService.MaxLines} lines.");
        RuleForEach(x => x.Lines).SetValidator(new PurchaseLineRequestValidator());
    }
}

public sealed class CancelPurchaseRequestValidator : AbstractValidator<CancelPurchaseRequest>
{
    public CancelPurchaseRequestValidator()
    {
        RuleFor(x => x.Date).NotEmpty().WithMessage("Enter the cancel date.");
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Say why it is cancelled.").MaximumLength(300);
    }
}

/// <summary>ERP module 08 — purchases (draft → posted → cancelled) and the vendors' payables.</summary>
[ApiController]
[Route("api/purchasing")]
[RequireModule(ErpModules.Purchasing)]
public sealed class PurchasesController(PurchaseService purchases, PayablesService payables) : ControllerBase
{
    /// <summary>Dashboard: purchases in the period against the period before, drafts, payables and overdue vendors.</summary>
    [HttpGet("dashboard")]
    [HasPermission(Permissions.Purchases.View)]
    public Task<PurchasingDashboard> Dashboard([FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromServices] PurchasingDashboardService dashboard, [FromServices] IClock clock, CancellationToken ct)
    {
        var end = to ?? BusinessDate.Of(clock.UtcNow);
        var start = from ?? new DateOnly(end.Year, end.Month, 1);
        if (start > end) throw ProblemException.BadRequest("date_range_invalid", "The start date is after the end date.");
        return dashboard.GetAsync(start, end, ct);
    }

    [HttpGet("purchases")]
    [HasPermission(Permissions.Purchases.View)]
    public Task<PagedResult<PurchaseListItem>> List(
        [FromQuery] PurchaseStatus? status, [FromQuery] Guid? vendorId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] PurchaseKind? kind,
        [FromQuery] Guid[]? ids, [FromQuery] string? search, CancellationToken ct, [FromQuery] int page = 1, [FromQuery] int pageSize = 50) =>
        purchases.ListAsync(status, vendorId, from, to, kind, ct, ids, search, new PageRequest(page, pageSize));

    /// <summary>Posted GRN lines of the vendor not on a bill yet: what a new bill can take.</summary>
    [HttpGet("grns/unbilled")]
    [HasPermission(Permissions.Purchases.View)]
    public Task<IReadOnlyList<UnbilledGrnLine>> Unbilled([FromQuery] Guid vendorId, CancellationToken ct) => purchases.UnbilledGrnLinesAsync(vendorId, ct);

    [HttpGet("purchases/returnable")]
    [HasPermission(Permissions.Purchases.View)]
    public Task<IReadOnlyList<ReturnableLine>> Returnable([FromQuery] Guid vendorId, [FromQuery] Guid? exceptId, CancellationToken ct) =>
        purchases.ReturnableLinesAsync(vendorId, exceptId, ct);

    [HttpGet("purchases/last-rates")]
    [HasPermission(Permissions.Purchases.View)]
    public Task<IReadOnlyList<LastPurchaseRate>> LastRates([FromQuery] Guid vendorId, [FromQuery] Guid productId, CancellationToken ct) =>
        purchases.LastRatesAsync(vendorId, productId, ct);

    [HttpGet("purchases/{id:guid}")]
    [HasPermission(Permissions.Purchases.View)]
    public Task<PurchaseDetail> Get(Guid id, CancellationToken ct) => purchases.GetAsync(id, ct);

    /// <summary>The bill's sales tax and total, as saving would work them out. Writes nothing.</summary>
    [HttpPost("purchases/preview")]
    [HasPermission(Permissions.Purchases.Manage)]
    public Task<PurchasePreview> Preview(SavePurchaseRequest body, CancellationToken ct) => purchases.PreviewAsync(body.ToCommand(), ct);

    /// <summary>Save a draft; <c>post=true</c> also posts it (needs Purchases.Post too).</summary>
    [HttpPost("purchases")]
    [HasPermission(Permissions.Purchases.Manage)]
    public async Task<IActionResult> Create(SavePurchaseRequest body, [FromQuery] bool post, [FromServices] IPermissionService permissions,
        CancellationToken ct)
    {
        Guid id;
        if (post)
        {
            await RequirePostAsync(permissions, ct);
            id = await purchases.CreateAndPostAsync(body.ToCommand(), ct);
        }
        else
        {
            id = await purchases.CreateAsync(body.ToCommand(), ct);
        }
        return StatusCode(201, await purchases.GetAsync(id, ct));
    }

    [HttpPut("purchases/{id:guid}")]
    [HasPermission(Permissions.Purchases.Manage)]
    public async Task<PurchaseDetail> Update(Guid id, SavePurchaseRequest body, CancellationToken ct)
    {
        await purchases.UpdateAsync(id, body.ToCommand(), ct);
        return await purchases.GetAsync(id, ct);
    }

    [HttpDelete("purchases/{id:guid}")]
    [HasPermission(Permissions.Purchases.Manage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await purchases.DeleteAsync(id, ct);
        return NoContent();
    }

    [HttpPost("purchases/{id:guid}/post")]
    [HasPermission(Permissions.Purchases.Post)]
    public async Task<PurchaseDetail> Post(Guid id, CancellationToken ct)
    {
        await purchases.PostAsync(id, ct);
        return await purchases.GetAsync(id, ct);
    }

    [HttpPost("purchases/{id:guid}/cancel")]
    [HasPermission(Permissions.Purchases.Post)]
    public async Task<PurchaseDetail> Cancel(Guid id, CancelPurchaseRequest body, CancellationToken ct)
    {
        await purchases.CancelAsync(id, body.Date, body.Reason, ct);
        return await purchases.GetAsync(id, ct);
    }

    /// <summary>Back to a draft to correct it; posting it again keeps its number.</summary>
    [HttpPost("purchases/{id:guid}/unpost")]
    [HasPermission(Permissions.Purchases.Post)]
    public async Task<PurchaseDetail> Unpost(Guid id, CancellationToken ct)
    {
        await purchases.UnpostAsync(id, ct);
        return await purchases.GetAsync(id, ct);
    }

    /// <summary>A posted purchase or GRN line weighed again: its batch takes the new weight, the bill stays.</summary>
    [HttpPost("purchases/{id:guid}/lines/{lineId:guid}/reweigh")]
    [HasPermission(Permissions.Purchases.Post)]
    public async Task<PurchaseDetail> Reweigh(Guid id, Guid lineId, ReweighRequest body, CancellationToken ct)
    {
        if (body.Reason is { Length: > 300 }) throw ProblemException.BadRequest(PurchasingErrors.Invalid, "The reason can be up to 300 characters.");
        await purchases.ReweighAsync(id, lineId, body.Qty, body.Reason, ct);
        return await purchases.GetAsync(id, ct);
    }

    [HttpGet("payables")]
    [HasPermission(Permissions.Purchases.View)]
    public Task<PayablesReport> Payables([FromQuery] DateOnly? asOf, [FromQuery] string? search, CancellationToken ct) =>
        payables.AgeingAsync(asOf, search, ct);

    [HttpGet("payables/{accountId:guid}/bills")]
    [HasPermission(Permissions.Purchases.View)]
    public async Task<IReadOnlyList<PayableBill>> Bills(Guid accountId, [FromQuery] DateOnly? asOf, CancellationToken ct) =>
        (await payables.OpenBillsAsync([accountId], asOf, ct)).GetValueOrDefault(accountId) ?? [];

    private async Task RequirePostAsync(IPermissionService permissions, CancellationToken ct)
    {
        var tenant = HttpContext.RequestServices.GetRequiredService<Core.Tenancy.ITenantContext>();
        if (tenant.TenantId is not { } tenantId || tenant.UserId is not { } userId
            || !await permissions.HasAsync(tenantId, userId, Permissions.Purchases.Post, ct))
            throw Core.Common.ProblemException.Forbidden("forbidden", "You may save drafts but not post purchases.");
    }
}

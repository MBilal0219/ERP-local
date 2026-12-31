using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Sales;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Accounts;
using EAS.PropertyERP.Modules.Sales;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Sales;

public sealed record SaleLineRequest(
    Guid ProductId, Guid ProductUnitId, decimal Qty, decimal Rate, decimal? DiscountPercent = null, decimal? DiscountAmount = null,
    Guid? BatchId = null, string? Notes = null, Guid? VariantId = null, bool IsReturn = false, Guid? ReturnOfLineId = null)
{
    public SaleLineInput ToInput() => new(ProductId, ProductUnitId, Qty, Rate, DiscountPercent, DiscountAmount, BatchId, Notes, VariantId, IsReturn, ReturnOfLineId);
}

public sealed record SaveSaleRequest(
    Guid? CustomerPartyId, string? WalkInName, string? WalkInPhone, Guid StoreId, DateOnly Date, PriceList PriceList, DateOnly? DueDate,
    string? CustomerRef, string? BiltyNo, string? VehicleNo, string? Notes, decimal Discount, decimal Freight, decimal ReceivedAmount,
    Guid? ReceivedAccountId, IReadOnlyList<SaleLineRequest> Lines, SaleKind Kind = SaleKind.Invoice)
{
    public SaveSaleCommand ToCommand() => new(CustomerPartyId, WalkInName, WalkInPhone, StoreId, Date, PriceList, DueDate, CustomerRef, BiltyNo,
        VehicleNo, Notes, Discount, Freight, ReceivedAmount, ReceivedAccountId, Lines.Select(l => l.ToInput()).ToList(), Kind);
}

public sealed record CancelSaleRequest(DateOnly Date, string Reason);

public sealed class SaleLineRequestValidator : AbstractValidator<SaleLineRequest>
{
    public SaleLineRequestValidator()
    {
        // A line back against its invoice takes the product and unit from that line.
        RuleFor(x => x.ProductId).NotEmpty().WithMessage("Choose a product on every line.").When(x => x.ReturnOfLineId is null);
        RuleFor(x => x.ProductUnitId).NotEmpty().WithMessage("Choose a unit on every line.").When(x => x.ReturnOfLineId is null);
        RuleFor(x => x.ReturnOfLineId).Null().When(x => !x.IsReturn).WithMessage("Only a return line names an invoice line.");
        RuleFor(x => x.Qty).GreaterThan(0).WithMessage("Every line needs a quantity above 0.").LessThanOrEqualTo(999_999_999m);
        RuleFor(x => x.Rate).InclusiveBetween(0, 999_999_999m);
        RuleFor(x => x.DiscountPercent).InclusiveBetween(0, 100).When(x => x.DiscountPercent is not null);
        RuleFor(x => x.DiscountAmount).InclusiveBetween(0, 999_999_999m).When(x => x.DiscountAmount is not null);
        RuleFor(x => x.Notes).MaximumLength(300);
    }
}

public sealed class SaveSaleRequestValidator : AbstractValidator<SaveSaleRequest>
{
    public SaveSaleRequestValidator()
    {
        RuleFor(x => x.StoreId).NotEmpty().WithMessage("Choose the store it goes out of.");
        RuleFor(x => x.Date).NotEmpty().WithMessage("Enter the date.");
        RuleFor(x => x.PriceList).IsInEnum();
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.WalkInName).MaximumLength(150);
        RuleFor(x => x.WalkInPhone).MaximumLength(30);
        RuleFor(x => x.CustomerRef).MaximumLength(60);
        RuleFor(x => x.BiltyNo).MaximumLength(60);
        RuleFor(x => x.VehicleNo).MaximumLength(30);
        RuleFor(x => x.Notes).MaximumLength(500);
        RuleFor(x => x.Discount).InclusiveBetween(0, 999_999_999m);
        RuleFor(x => x.Freight).InclusiveBetween(0, 999_999_999m);
        RuleFor(x => x.ReceivedAmount).InclusiveBetween(-999_999_999m, 999_999_999m);   // below 0 = paid back on a credit
        RuleFor(x => x.Lines).NotEmpty().WithMessage("Add at least one product.")
            .Must(l => l is null || l.Count <= SaleService.MaxLines).WithMessage($"At most {SaleService.MaxLines} lines.");
        RuleForEach(x => x.Lines).SetValidator(new SaleLineRequestValidator());
    }
}

public sealed class CancelSaleRequestValidator : AbstractValidator<CancelSaleRequest>
{
    public CancelSaleRequestValidator()
    {
        RuleFor(x => x.Date).NotEmpty().WithMessage("Enter the cancel date.");
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Say why it is cancelled.").MaximumLength(300);
    }
}

public sealed class SalesSettingsValidator : AbstractValidator<SalesSettingsItem>
{
    public SalesSettingsValidator()
    {
        RuleFor(x => x.CreditLimit).IsInEnum();
        RuleFor(x => x.BelowCost).IsInEnum();
        RuleFor(x => x.DefaultPriceList).IsInEnum();
    }
}

/// <summary>ERP module 10 — sales invoices (draft → posted → cancelled), customers' receivables and the sales rules.</summary>
[ApiController]
[Route("api/sales")]
[RequireModule(ErpModules.Sales)]
public sealed class SalesController(SaleService sales, ReceivablesService receivables, SalesSettingsService settings) : ControllerBase
{
    [HttpGet("invoices")]
    [HasPermission(Permissions.Sales.View)]
    public Task<PagedResult<SaleListItem>> List(
        [FromQuery] SaleStatus? status, [FromQuery] Guid? customerId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] SaleKind? kind,
        [FromQuery] Guid[]? ids, [FromQuery] string? search, CancellationToken ct, [FromQuery] int page = 1, [FromQuery] int pageSize = 50) =>
        sales.ListAsync(status, customerId, from, to, ct, kind, ids, search, new PageRequest(page, pageSize));

    /// <summary>Posted invoice lines goods can still come back on: the customer's, or (walk-in) found by invoice no.</summary>
    [HttpGet("invoices/returnable")]
    [HasPermission(Permissions.Sales.View)]
    public Task<IReadOnlyList<ReturnableSaleLine>> Returnable([FromQuery] Guid? customerId, [FromQuery] string? search, [FromQuery] Guid? exceptId,
        CancellationToken ct) => sales.ReturnableAsync(customerId, search, exceptId, ct);

    [HttpGet("invoices/{id:guid}")]
    [HasPermission(Permissions.Sales.View)]
    public Task<SaleDetail> Get(Guid id, CancellationToken ct) => sales.GetAsync(id, ct);

    /// <summary>What posting would do: each line's FIFO cost and profit, short stock, below cost, the credit limit. Writes nothing.</summary>
    [HttpPost("invoices/preview")]
    [HasPermission(Permissions.Sales.Manage)]
    public Task<SalePreview> Preview(SaveSaleRequest body, [FromQuery] Guid? id, CancellationToken ct) => sales.PreviewAsync(body.ToCommand(), ct, id);

    /// <summary>Save a draft; <c>post=true</c> also posts it (needs Sales.Post too).</summary>
    [HttpPost("invoices")]
    [HasPermission(Permissions.Sales.Manage)]
    public async Task<IActionResult> Create(SaveSaleRequest body, [FromQuery] bool post, [FromServices] IPermissionService permissions, CancellationToken ct)
    {
        Guid id;
        if (post)
        {
            await RequirePostAsync(permissions, ct);
            id = await sales.CreateAndPostAsync(body.ToCommand(), ct);
        }
        else
        {
            id = await sales.CreateAsync(body.ToCommand(), ct);
        }
        return StatusCode(201, await sales.GetAsync(id, ct));
    }

    [HttpPut("invoices/{id:guid}")]
    [HasPermission(Permissions.Sales.Manage)]
    public async Task<SaleDetail> Update(Guid id, SaveSaleRequest body, CancellationToken ct)
    {
        await sales.UpdateAsync(id, body.ToCommand(), ct);
        return await sales.GetAsync(id, ct);
    }

    [HttpDelete("invoices/{id:guid}")]
    [HasPermission(Permissions.Sales.Manage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await sales.DeleteAsync(id, ct);
        return NoContent();
    }

    [HttpPost("invoices/{id:guid}/post")]
    [HasPermission(Permissions.Sales.Post)]
    public async Task<SaleDetail> Post(Guid id, CancellationToken ct)
    {
        await sales.PostAsync(id, ct);
        return await sales.GetAsync(id, ct);
    }

    [HttpPost("invoices/{id:guid}/cancel")]
    [HasPermission(Permissions.Sales.Post)]
    public async Task<SaleDetail> Cancel(Guid id, CancelSaleRequest body, CancellationToken ct)
    {
        await sales.CancelAsync(id, body.Date, body.Reason, ct);
        return await sales.GetAsync(id, ct);
    }

    [HttpGet("receivables")]
    [HasPermission(Permissions.Sales.View)]
    public Task<ReceivablesReport> Receivables([FromQuery] DateOnly? asOf, [FromQuery] string? search, CancellationToken ct) =>
        receivables.AgeingAsync(asOf, search, ct);

    [HttpGet("receivables/{accountId:guid}/bills")]
    [HasPermission(Permissions.Sales.View)]
    public async Task<IReadOnlyList<ReceivableBill>> Bills(Guid accountId, [FromQuery] DateOnly? asOf, CancellationToken ct) =>
        (await receivables.OpenBillsAsync([accountId], asOf, ct)).GetValueOrDefault(accountId) ?? [];

    /// <summary>Dashboard: sales in the period (net of returns) against the period before, returns and drafts.</summary>
    [HttpGet("dashboard")]
    [HasPermission(Permissions.Sales.View)]
    public Task<SalesDashboard> Dashboard([FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromServices] SalesDashboardService dashboard, [FromServices] IClock clock, CancellationToken ct)
    {
        var end = to ?? BusinessDate.Of(clock.UtcNow);
        var start = from ?? new DateOnly(end.Year, end.Month, 1);
        if (start > end) throw ProblemException.BadRequest("date_range_invalid", "The start date is after the end date.");
        return dashboard.GetAsync(start, end, ct);
    }

    /// <summary>The sales rules; every sales user reads them (the screen warns by them).</summary>
    [HttpGet("settings")]
    [HasPermission(Permissions.Sales.View)]
    public Task<SalesSettingsItem> Settings(CancellationToken ct) => settings.GetAsync(ct);

    /// <summary>Changing the rules is an organization setting (Settings.Manage), as in eas-accounts' Sales Control.</summary>
    [HttpPut("settings")]
    [HasPermission(Permissions.Settings.Manage)]
    public Task<SalesSettingsItem> SaveSettings(SalesSettingsItem body, CancellationToken ct) => settings.SaveAsync(body, ct);

    private async Task RequirePostAsync(IPermissionService permissions, CancellationToken ct)
    {
        var tenant = HttpContext.RequestServices.GetRequiredService<Core.Tenancy.ITenantContext>();
        if (tenant.TenantId is not { } tenantId || tenant.UserId is not { } userId
            || !await permissions.HasAsync(tenantId, userId, Permissions.Sales.Post, ct))
            throw Core.Common.ProblemException.Forbidden("forbidden", "You may save drafts but not post invoices.");
    }
}

using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Modules.Accounts;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Core.Stock;
using EAS.PropertyERP.Modules.Stock.Documents;
using EAS.PropertyERP.Modules.Stock.Reports;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Stock;

public sealed record StockLineRequest(
    Guid ProductId, Guid ProductUnitId, decimal Qty, decimal? Rate = null, Guid? BatchId = null, string? BatchNo = null, string? Notes = null,
    Guid? VariantId = null, DateOnly? Expiry = null, DateOnly? MfgDate = null)
{
    public StockLineInput ToInput() => new(ProductId, ProductUnitId, Qty, Rate, BatchId, BatchNo, Notes, VariantId, Expiry, MfgDate);
}

public sealed record PostOpeningRequest(Guid StoreId, DateOnly Date, string? Notes, IReadOnlyList<StockLineRequest> Lines)
{
    public PostOpeningCommand ToCommand() => new(StoreId, Date, Notes, Lines.Select(l => l.ToInput()).ToList());
}

public sealed record PostTransferRequest(Guid FromStoreId, Guid ToStoreId, DateOnly Date, string? Notes, IReadOnlyList<StockLineRequest> Lines)
{
    public PostTransferCommand ToCommand() => new(FromStoreId, ToStoreId, Date, Notes, Lines.Select(l => l.ToInput()).ToList());
}

public sealed record PostCountRequest(Guid StoreId, DateOnly Date, string? Notes, IReadOnlyList<StockLineRequest> Lines)
{
    public PostCountCommand ToCommand() => new(StoreId, Date, Notes, Lines.Select(l => l.ToInput()).ToList());
}

public sealed class StockLineRequestValidator : AbstractValidator<StockLineRequest>
{
    public StockLineRequestValidator()
    {
        RuleFor(x => x.ProductId).NotEmpty().WithMessage("Choose a product on every line.");
        RuleFor(x => x.ProductUnitId).NotEmpty().WithMessage("Choose a unit on every line.");
        RuleFor(x => x.Qty).InclusiveBetween(0, 999_999_999m);
        RuleFor(x => x.Rate).InclusiveBetween(0, 999_999_999m).When(x => x.Rate is not null);
        RuleFor(x => x.BatchNo).MaximumLength(60);
        RuleFor(x => x.Notes).MaximumLength(300);
    }
}

public sealed class PostOpeningRequestValidator : AbstractValidator<PostOpeningRequest>
{
    public PostOpeningRequestValidator()
    {
        RuleFor(x => x.StoreId).NotEmpty().WithMessage("Choose the store.");
        RuleFor(x => x.Date).NotEmpty().WithMessage("Enter the date.");
        RuleFor(x => x.Notes).MaximumLength(500);
        RuleFor(x => x.Lines).NotEmpty().WithMessage("Add at least one product.")
            .Must(l => l is null || l.Count <= StockDocumentService.MaxLines).WithMessage($"At most {StockDocumentService.MaxLines} lines.");
        RuleForEach(x => x.Lines).SetValidator(new StockLineRequestValidator());
    }
}

public sealed class PostTransferRequestValidator : AbstractValidator<PostTransferRequest>
{
    public PostTransferRequestValidator()
    {
        RuleFor(x => x.FromStoreId).NotEmpty().WithMessage("Choose the store it leaves.");
        RuleFor(x => x.ToStoreId).NotEmpty().WithMessage("Choose the store it goes to.");
        RuleFor(x => x.Date).NotEmpty().WithMessage("Enter the date.");
        RuleFor(x => x.Notes).MaximumLength(500);
        RuleFor(x => x.Lines).NotEmpty().WithMessage("Add at least one product.")
            .Must(l => l is null || l.Count <= StockDocumentService.MaxLines).WithMessage($"At most {StockDocumentService.MaxLines} lines.");
        RuleForEach(x => x.Lines).SetValidator(new StockLineRequestValidator());
    }
}

public sealed class PostCountRequestValidator : AbstractValidator<PostCountRequest>
{
    public PostCountRequestValidator()
    {
        RuleFor(x => x.StoreId).NotEmpty().WithMessage("Choose the store.");
        RuleFor(x => x.Date).NotEmpty().WithMessage("Enter the date.");
        RuleFor(x => x.Notes).MaximumLength(500);
        RuleFor(x => x.Lines).NotEmpty().WithMessage("Add at least one product.")
            .Must(l => l is null || l.Count <= StockDocumentService.MaxLines).WithMessage($"At most {StockDocumentService.MaxLines} lines.");
        RuleForEach(x => x.Lines).SetValidator(new StockLineRequestValidator());
    }
}

/// <summary>ERP module 07 steps 4–5 — stock by product / store / batch, the stock card, FIFO preview, and stock documents.</summary>
[ApiController]
[Route("api/stock")]
[RequireModule(ErpModules.Stock)]
public sealed class StockController(StockReportService reports, StockDocumentService documents) : ControllerBase
{
    /// <summary>Dashboard: stock held now, low items, and movements in the period (default: this month so far).</summary>
    [HttpGet("dashboard")]
    [HasPermission(Permissions.Stock.View)]
    public Task<StockDashboard> Dashboard([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] Guid? storeId,
        [FromServices] StockDashboardService dashboard, [FromServices] IClock clock, CancellationToken ct)
    {
        var end = to ?? BusinessDate.Of(clock.UtcNow);
        var start = from ?? new DateOnly(end.Year, end.Month, 1);
        if (start > end) throw ProblemException.BadRequest("date_range_invalid", "The start date is after the end date.");
        return dashboard.GetAsync(start, end, storeId, ct);
    }

    [HttpGet("balances")]
    [HasPermission(Permissions.Stock.View)]
    public Task<StockBalanceReport> Balances(
        [FromQuery] Guid? storeId, [FromQuery] ProductType? type, [FromQuery] string? search, [FromQuery] bool byStore = false,
        [FromQuery] bool includeZero = false, CancellationToken ct = default) =>
        reports.BalancesAsync(storeId, type, search, byStore, includeZero, ct);

    [HttpGet("products/{productId:guid}/batches")]
    [HasPermission(Permissions.Stock.View)]
    public Task<IReadOnlyList<StockBatchRow>> Batches(Guid productId, [FromQuery] Guid? storeId, [FromQuery] bool includeEmpty = false, CancellationToken ct = default) =>
        reports.BatchesAsync(productId, storeId, includeEmpty, ct);

    /// <summary>Open stock of dated batches by how long each has left: expired, near expiry or fine.</summary>
    [HttpGet("expiry")]
    [HasPermission(Permissions.Stock.View)]
    public Task<IReadOnlyList<BatchExpiryRow>> Expiry([FromQuery] Guid? storeId, [FromQuery] int? withinDays, CancellationToken ct) =>
        reports.ExpiryAsync(storeId, withinDays, ct);

    /// <summary>Stock of each variant of a product (colour × size picker); a store narrows it.</summary>
    [HttpGet("products/{productId:guid}/variants")]
    [HasPermission(Permissions.Stock.View)]
    public Task<IReadOnlyList<StockVariantRow>> Variants(Guid productId, [FromQuery] Guid? storeId, CancellationToken ct) =>
        reports.VariantStockAsync(productId, storeId, ct);

    [HttpGet("products/{productId:guid}/movements")]
    [HasPermission(Permissions.Stock.View)]
    public Task<StockMovementReport> Movements(Guid productId, [FromQuery] Guid? storeId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct) =>
        reports.MovementsAsync(productId, storeId, from, to, ct);

    /// <summary>Batches of a product's variant (none = the default variant) in a store and what a quantity (in base units) would take FIFO.</summary>
    [HttpGet("pick")]
    [HasPermission(Permissions.Stock.View)]
    public Task<StockPickPreview> Pick(
        [FromQuery] Guid storeId, [FromQuery] Guid productId, [FromQuery] decimal? qty, [FromQuery] Guid? batchId, [FromQuery] Guid? variantId, CancellationToken ct) =>
        reports.PickAsync(storeId, productId, variantId, qty, batchId, ct);

    [HttpGet("stores/{storeId:guid}/count-sheet")]
    [HasPermission(Permissions.Stock.View)]
    public Task<IReadOnlyList<StockBalanceRow>> CountSheet(Guid storeId, CancellationToken ct) => reports.CountSheetAsync(storeId, ct);

    [HttpGet("documents")]
    [HasPermission(Permissions.Stock.View)]
    public Task<IReadOnlyList<StockDocumentListItem>> Documents([FromQuery] StockDocumentKind? kind, CancellationToken ct) => documents.ListAsync(kind, ct);

    [HttpGet("documents/{id:guid}")]
    [HasPermission(Permissions.Stock.View)]
    public Task<StockDocumentDetail> Document(Guid id, CancellationToken ct) => documents.GetAsync(id, ct);

    [HttpPost("documents/opening")]
    [HasPermission(Permissions.Stock.Post)]
    public async Task<IActionResult> Opening(PostOpeningRequest body, CancellationToken ct) =>
        StatusCode(201, await documents.GetAsync(await documents.PostOpeningAsync(body.ToCommand(), ct), ct));

    [HttpPost("documents/transfer")]
    [HasPermission(Permissions.Stock.Post)]
    public async Task<IActionResult> Transfer(PostTransferRequest body, CancellationToken ct) =>
        StatusCode(201, await documents.GetAsync(await documents.PostTransferAsync(body.ToCommand(), ct), ct));

    [HttpPost("documents/count")]
    [HasPermission(Permissions.Stock.Post)]
    public async Task<IActionResult> Count(PostCountRequest body, CancellationToken ct) =>
        StatusCode(201, await documents.GetAsync(await documents.PostCountAsync(body.ToCommand(), ct), ct));
}

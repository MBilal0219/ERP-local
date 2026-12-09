using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Accounts.Posting;
using EAS.PropertyERP.Modules.Accounts.Vouchers;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Accounts.Vouchers;

public sealed record VoucherLineRequest(Guid AccountId, decimal Debit, decimal Credit, string? Narration);

public sealed record PostVoucherRequest(
    string VoucherType, Guid? BranchId, DateOnly Date, string? Narration, string? Reference, IReadOnlyList<VoucherLineRequest> Lines)
{
    public SaveVoucherCommand ToCommand() => new(VoucherType, BranchId, Date, Narration, Reference,
        Lines.Select(l => new PostLine(l.AccountId, l.Debit, l.Credit, l.Narration)).ToList());
}

public sealed record ReverseVoucherRequest(DateOnly Date, string Reason);

public sealed class VoucherListQuery
{
    public string? Type { get; init; }
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
    public string? Search { get; init; }
    public Guid? PartyId { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 50;
    public VoucherFilter ToFilter() => new(Type, From, To, Search, PartyId, Page, PageSize);
}

public sealed class VoucherListQueryValidator : AbstractValidator<VoucherListQuery>
{
    public VoucherListQueryValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, PageRequest.MaxPageSize);
        RuleFor(x => x.Search).MaximumLength(100);
        RuleFor(x => x.Type).MaximumLength(10);
    }
}

public sealed class PostVoucherRequestValidator : AbstractValidator<PostVoucherRequest>
{
    public PostVoucherRequestValidator()
    {
        RuleFor(x => x.VoucherType).NotEmpty().MaximumLength(10);
        RuleFor(x => x.Date).NotEmpty().WithMessage("Enter the date.");
        RuleFor(x => x.Narration).MaximumLength(500);
        RuleFor(x => x.Reference).MaximumLength(100);
        RuleFor(x => x.Lines).NotEmpty().WithMessage("Add at least one line.").Must(l => l is null || l.Count <= 500).WithMessage("At most 500 lines.");
        RuleForEach(x => x.Lines).ChildRules(l =>
        {
            l.RuleFor(x => x.AccountId).NotEmpty().WithMessage("Choose an account on every line.");
            l.RuleFor(x => x.Debit).InclusiveBetween(0, 9_999_999_999_999m);
            l.RuleFor(x => x.Credit).InclusiveBetween(0, 9_999_999_999_999m);
            l.RuleFor(x => x.Narration).MaximumLength(500);
        });
    }
}

public sealed class ReverseVoucherRequestValidator : AbstractValidator<ReverseVoucherRequest>
{
    public ReverseVoucherRequestValidator()
    {
        RuleFor(x => x.Date).NotEmpty().WithMessage("Enter the date.");
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Enter a reason.").MaximumLength(300);
    }
}

/// <summary>ERP module 03 — journal, cash, bank and opening vouchers. Posted vouchers are only ever reversed.</summary>
[ApiController]
[Route("api/accounts/vouchers")]
[RequireModule(ErpModules.Accounts)]
public sealed class VouchersController(VoucherService vouchers) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.Vouchers.View)]
    public Task<PagedResult<VoucherListItem>> List([FromQuery] VoucherListQuery query, CancellationToken ct) => vouchers.ListAsync(query.ToFilter(), ct);

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.Vouchers.View)]
    public Task<VoucherDetails> Get(Guid id, CancellationToken ct) => vouchers.GetAsync(id, ct);

    [HttpGet("{id:guid}/print")]
    [HasPermission(Permissions.Vouchers.View)]
    public Task<VoucherPrint> Print(Guid id, CancellationToken ct) => vouchers.PrintAsync(id, ct);

    [HttpPost]
    [HasPermission(Permissions.Vouchers.Create)]
    public async Task<IActionResult> Post(PostVoucherRequest body, CancellationToken ct) =>
        StatusCode(201, await vouchers.GetAsync(await vouchers.PostAsync(body.ToCommand(), ct), ct));

    [HttpPost("{id:guid}/reverse")]
    [HasPermission(Permissions.Vouchers.Reverse)]
    public async Task<VoucherDetails> Reverse(Guid id, ReverseVoucherRequest body, CancellationToken ct) =>
        await vouchers.GetAsync(await vouchers.ReverseAsync(id, body.Date, body.Reason, ct), ct);
}

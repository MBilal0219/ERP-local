using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Accounts.Cheques;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Accounts.Cheques;

public sealed record ReceiveChequeRequest(
    Guid? BranchId, Guid AccountId, string ChequeNo, string BankName, DateOnly ChequeDate, DateOnly EntryDate, decimal Amount,
    string? Narration, string? Reference)
{
    public ReceiveChequeCommand ToCommand() => new(BranchId, AccountId, ChequeNo, BankName, ChequeDate, EntryDate, Amount, Narration, Reference);
}

public sealed record IssueChequeRequest(
    Guid? BranchId, Guid AccountId, Guid BankAccountId, string ChequeNo, DateOnly ChequeDate, DateOnly EntryDate, decimal Amount,
    string? Narration, string? Reference)
{
    public IssueChequeCommand ToCommand() => new(BranchId, AccountId, BankAccountId, ChequeNo, ChequeDate, EntryDate, Amount, Narration, Reference);
}

public sealed class ChequeListQuery
{
    public ChequeDirection? Direction { get; init; }
    public ChequeStatus? Status { get; init; }
    public bool Pending { get; init; }
    public DateOnly? DueFrom { get; init; }
    public DateOnly? DueTo { get; init; }
    public Guid? AccountId { get; init; }
    public string? Search { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 50;
    public ChequeFilter ToFilter() => new(Direction, Status, Pending, DueFrom, DueTo, AccountId, Search, Page, PageSize);
}

public sealed class ChequeListQueryValidator : AbstractValidator<ChequeListQuery>
{
    public ChequeListQueryValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, PageRequest.MaxPageSize);
        RuleFor(x => x.Search).MaximumLength(100);
        RuleFor(x => x.Direction).IsInEnum();
        RuleFor(x => x.Status).IsInEnum();
    }
}

public sealed class ReceiveChequeRequestValidator : AbstractValidator<ReceiveChequeRequest>
{
    public ReceiveChequeRequestValidator()
    {
        RuleFor(x => x.AccountId).NotEmpty().WithMessage("Choose who the cheque is from.");
        RuleFor(x => x.ChequeNo).NotEmpty().WithMessage("Enter the cheque number.").MaximumLength(30);
        RuleFor(x => x.BankName).NotEmpty().WithMessage("Enter the bank the cheque is drawn on.").MaximumLength(150);
        RuleFor(x => x.ChequeDate).NotEmpty().WithMessage("Enter the cheque date.");
        RuleFor(x => x.EntryDate).NotEmpty().WithMessage("Enter the date received.");
        RuleFor(x => x.Amount).GreaterThan(0).WithMessage("Enter the cheque amount.").LessThanOrEqualTo(9_999_999_999_999m);
        RuleFor(x => x.Narration).MaximumLength(500);
        RuleFor(x => x.Reference).MaximumLength(100);
    }
}

public sealed class IssueChequeRequestValidator : AbstractValidator<IssueChequeRequest>
{
    public IssueChequeRequestValidator()
    {
        RuleFor(x => x.AccountId).NotEmpty().WithMessage("Choose who the cheque is for.");
        RuleFor(x => x.BankAccountId).NotEmpty().WithMessage("Choose the bank account.");
        RuleFor(x => x.ChequeNo).NotEmpty().WithMessage("Enter the cheque number.").MaximumLength(30);
        RuleFor(x => x.ChequeDate).NotEmpty().WithMessage("Enter the cheque date.");
        RuleFor(x => x.EntryDate).NotEmpty().WithMessage("Enter the date issued.");
        RuleFor(x => x.Amount).GreaterThan(0).WithMessage("Enter the cheque amount.").LessThanOrEqualTo(9_999_999_999_999m);
        RuleFor(x => x.Narration).MaximumLength(500);
        RuleFor(x => x.Reference).MaximumLength(100);
    }
}

/// <summary>ERP module 04 — the cheque register: cheques received and issued, each with its voucher and timeline.</summary>
[ApiController]
[Route("api/accounts/cheques")]
[RequireModule(ErpModules.Accounts)]
public sealed class ChequesController(ChequeService cheques) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.Vouchers.View)]
    public Task<ChequeRegister> List([FromQuery] ChequeListQuery query, CancellationToken ct) => cheques.ListAsync(query.ToFilter(), ct);

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.Vouchers.View)]
    public Task<ChequeDetails> Get(Guid id, CancellationToken ct) => cheques.GetAsync(id, ct);

    [HttpPost("received")]
    [HasPermission(Permissions.Vouchers.Create)]
    public async Task<IActionResult> Receive(ReceiveChequeRequest body, CancellationToken ct) =>
        StatusCode(201, await cheques.GetAsync(await cheques.ReceiveAsync(body.ToCommand(), ct), ct));

    [HttpPost("issued")]
    [HasPermission(Permissions.Vouchers.Create)]
    public async Task<IActionResult> Issue(IssueChequeRequest body, CancellationToken ct) =>
        StatusCode(201, await cheques.GetAsync(await cheques.IssueAsync(body.ToCommand(), ct), ct));
}

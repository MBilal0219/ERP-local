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

public sealed record ChequeActionRequest(
    DateOnly Date, Guid? BankAccountId, Guid? ToAccountId, string? Reason, decimal? Charges, BounceChargesTo? ChargesTo)
{
    public ChequeActionCommand ToCommand(ChequeAction action) => new(action, Date, BankAccountId, ToAccountId, Reason, Charges, ChargesTo);
}

public sealed record ClearChequesRequest(IReadOnlyList<Guid> Ids, DateOnly Date, Guid? BankAccountId);

public sealed class ChequeActionRequestValidator : AbstractValidator<ChequeActionRequest>
{
    public ChequeActionRequestValidator()
    {
        RuleFor(x => x.Date).NotEmpty().WithMessage("Enter the date.");
        RuleFor(x => x.Reason).MaximumLength(200);
        RuleFor(x => x.Charges).InclusiveBetween(0, 9_999_999_999m);
        RuleFor(x => x.ChargesTo).IsInEnum();
    }
}

public sealed class ClearChequesRequestValidator : AbstractValidator<ClearChequesRequest>
{
    public ClearChequesRequestValidator()
    {
        RuleFor(x => x.Date).NotEmpty().WithMessage("Enter the date.");
        RuleFor(x => x.Ids).NotEmpty().WithMessage("Choose the cheques.").Must(i => i is null || i.Count <= ChequeService.MaxClearTogether);
    }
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

    [HttpGet("bounced-by-party")]
    [HasPermission(Permissions.Vouchers.View)]
    public Task<IReadOnlyList<BouncedByParty>> BouncedByParty(CancellationToken ct) => cheques.BouncedByPartyAsync(ct);

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.Vouchers.View)]
    public Task<ChequeDetails> Get(Guid id, CancellationToken ct) => cheques.GetAsync(id, ct);

    [HttpPost("received")]
    [HasPermission(Permissions.Vouchers.Create)]
    public async Task<IActionResult> Receive(ReceiveChequeRequest body, CancellationToken ct) =>
        StatusCode(201, await cheques.GetAsync(await cheques.ReceiveAsync(body.ToCommand(), ct), ct));

    [HttpPost("clear")]
    [HasPermission(Permissions.Vouchers.Create)]
    public async Task<object> ClearMany(ClearChequesRequest body, CancellationToken ct) =>
        new { cleared = await cheques.ClearManyAsync(new ClearChequesCommand(body.Ids, body.Date, body.BankAccountId), ct) };

    [HttpPost("{id:guid}/deposit")]
    [HasPermission(Permissions.Vouchers.Create)]
    public Task<ChequeDetails> Deposit(Guid id, ChequeActionRequest body, CancellationToken ct) => ActAsync(id, body, ChequeAction.Deposit, ct);

    [HttpPost("{id:guid}/clear")]
    [HasPermission(Permissions.Vouchers.Create)]
    public Task<ChequeDetails> Clear(Guid id, ChequeActionRequest body, CancellationToken ct) => ActAsync(id, body, ChequeAction.Clear, ct);

    [HttpPost("{id:guid}/bounce")]
    [HasPermission(Permissions.Vouchers.Create)]
    public Task<ChequeDetails> Bounce(Guid id, ChequeActionRequest body, CancellationToken ct) => ActAsync(id, body, ChequeAction.Bounce, ct);

    [HttpPost("{id:guid}/endorse")]
    [HasPermission(Permissions.Vouchers.Create)]
    public Task<ChequeDetails> Endorse(Guid id, ChequeActionRequest body, CancellationToken ct) => ActAsync(id, body, ChequeAction.Endorse, ct);

    /// <summary>Reverses the cheque's voucher, so it needs the reversing right.</summary>
    [HttpPost("{id:guid}/cancel")]
    [HasPermission(Permissions.Vouchers.Reverse)]
    public Task<ChequeDetails> Cancel(Guid id, ChequeActionRequest body, CancellationToken ct) => ActAsync(id, body, ChequeAction.Cancel, ct);

    private async Task<ChequeDetails> ActAsync(Guid id, ChequeActionRequest body, ChequeAction action, CancellationToken ct)
    {
        await cheques.ActAsync(id, body.ToCommand(action), ct);
        return await cheques.GetAsync(id, ct);
    }

    [HttpPost("issued")]
    [HasPermission(Permissions.Vouchers.Create)]
    public async Task<IActionResult> Issue(IssueChequeRequest body, CancellationToken ct) =>
        StatusCode(201, await cheques.GetAsync(await cheques.IssueAsync(body.ToCommand(), ct), ct));
}

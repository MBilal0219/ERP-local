using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Accounts.Chart;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Accounts.Chart;

public sealed record CreateAccountRequest(
    Guid ParentId, string Name, string? NameUr, string? Description, bool IsPostable, AccountType? Type = null,
    decimal OpeningBalance = 0, DateOnly? OpeningDate = null, Guid? BranchId = null,
    bool? IsControl = null, DashboardBalanceType? BalanceType = null, bool IsCoaItem = true, AccountDetails? Details = null);
public sealed record UpdateAccountRequest(
    string Name, string? NameUr, string? Description, bool IsActive, bool IsFrozen, AccountType? Type = null,
    bool? IsControl = null, DashboardBalanceType? BalanceType = null, bool? IsCoaItem = null, AccountDetails? Details = null);
public sealed record MoveAccountRequest(Guid ParentId);
public sealed record ReorderAccountRequest(bool Up);

public sealed class CreateAccountRequestValidator : AbstractValidator<CreateAccountRequest>
{
    public CreateAccountRequestValidator()
    {
        RuleFor(x => x.ParentId).NotEmpty().WithMessage("Choose a group.");
        RuleFor(x => x.Name).NotEmpty().WithMessage("Enter the account name.").MaximumLength(150);
        RuleFor(x => x.NameUr).MaximumLength(150);
        RuleFor(x => x.Description).MaximumLength(500);
        RuleFor(x => x.Type).IsInEnum().When(x => x.Type.HasValue).WithMessage("Choose a kind.");
        RuleFor(x => x.OpeningBalance).InclusiveBetween(-9_999_999_999_999m, 9_999_999_999_999m);
    }
}

public sealed class UpdateAccountRequestValidator : AbstractValidator<UpdateAccountRequest>
{
    public UpdateAccountRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Enter the account name.").MaximumLength(150);
        RuleFor(x => x.NameUr).MaximumLength(150);
        RuleFor(x => x.Description).MaximumLength(500);
        RuleFor(x => x.Type).IsInEnum().When(x => x.Type.HasValue).WithMessage("Choose a kind.");
    }
}

public sealed class MoveAccountRequestValidator : AbstractValidator<MoveAccountRequest>
{
    public MoveAccountRequestValidator() => RuleFor(x => x.ParentId).NotEmpty().WithMessage("Choose a group.");
}

/// <summary>ERP module 03 — the chart of accounts tree.</summary>
[ApiController]
[Route("api/accounts/chart")]
[RequireModule(ErpModules.Accounts)]
public sealed class ChartController(ChartService chart) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.Accounts.View)]
    public Task<IReadOnlyList<ChartNode>> Tree([FromQuery] DateOnly? asOf, CancellationToken ct) => chart.TreeAsync(asOf, ct);

    /// <summary>Accounts to pick on a form, optionally of certain types (?types=Cash&amp;types=Bank).</summary>
    [HttpGet("options")]
    [HasPermission(Permissions.Accounts.View, Permissions.Vouchers.Create, Permissions.AccountReports.View)]
    public Task<IReadOnlyList<AccountOption>> Options([FromQuery] AccountType[]? types, CancellationToken ct) => chart.OptionsAsync(types, ct);

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.Accounts.View)]
    public Task<ChartNode> Get(Guid id, CancellationToken ct) => chart.GetAsync(id, ct);

    [HttpPost]
    [HasPermission(Permissions.Accounts.Manage)]
    public async Task<IActionResult> Create(CreateAccountRequest body, CancellationToken ct) =>
        StatusCode(201, await chart.GetAsync(await chart.CreateAsync(new CreateAccountCommand(body.ParentId, body.Name, body.NameUr, body.Description, body.IsPostable, body.Type,
            body.OpeningBalance, body.OpeningDate, body.BranchId, body.IsControl, body.BalanceType, body.IsCoaItem, body.Details), ct), ct));

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.Accounts.Manage)]
    public async Task<ChartNode> Update(Guid id, UpdateAccountRequest body, CancellationToken ct)
    {
        await chart.UpdateAsync(id, new UpdateAccountCommand(body.Name, body.NameUr, body.Description, body.IsActive, body.IsFrozen, body.Type,
            body.IsControl, body.BalanceType, body.IsCoaItem, body.Details), ct);
        return await chart.GetAsync(id, ct);
    }

    [HttpPost("{id:guid}/move")]
    [HasPermission(Permissions.Accounts.Manage)]
    public async Task<ChartNode> Move(Guid id, MoveAccountRequest body, CancellationToken ct)
    {
        await chart.MoveAsync(id, body.ParentId, ct);
        return await chart.GetAsync(id, ct);
    }

    /// <summary>Moves the node one place up or down among its siblings (Chart of Accounts order).</summary>
    [HttpPost("{id:guid}/reorder")]
    [HasPermission(Permissions.Accounts.Manage)]
    public async Task<IActionResult> Reorder(Guid id, ReorderAccountRequest body, CancellationToken ct)
    {
        await chart.ReorderAsync(id, body.Up, ct);
        return NoContent();
    }

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.Accounts.Manage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await chart.DeleteAsync(id, ct);
        return NoContent();
    }
}

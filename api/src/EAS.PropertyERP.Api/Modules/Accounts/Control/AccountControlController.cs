using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Accounts.Control;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Accounts.Control;

public sealed record SaveAccountControlRequest(
    bool IsActive, bool UseMainGroup, bool UseGroup, int MaxGroupDepth, bool RequireAllEnabledLevels, bool AllowDirectAccountUnderControl,
    bool UseAccountClass, bool ShowExtraDetails, bool UseCountry, bool UseCurrency, string? SalePersonLabel, bool MultiSalePerson,
    IReadOnlyList<Guid>? SalePersonControlIds, bool DayBookPrintBalance);

public sealed record SaveAccountMasterRequest(string Name, string? NameUr = null, string? Code = null, decimal? RatePkr = null, bool IsActive = true);

public sealed class SaveAccountControlRequestValidator : AbstractValidator<SaveAccountControlRequest>
{
    public SaveAccountControlRequestValidator()
    {
        RuleFor(x => x.MaxGroupDepth).InclusiveBetween(1, AccountControlSettings.MaxGroupDepthLimit).WithMessage("Group depth is 1 to 10.");
        RuleFor(x => x.SalePersonLabel).MaximumLength(50);
    }
}

public sealed class MigrationTargetValidator : AbstractValidator<MigrationTarget>
{
    public MigrationTargetValidator()
    {
        RuleFor(x => x.Mode).IsInEnum();
        RuleFor(x => x.MaxGroupDepth).InclusiveBetween(1, AccountControlSettings.MaxGroupDepthLimit).WithMessage("Group depth is 1 to 10.");
    }
}

public sealed class SaveAccountMasterRequestValidator : AbstractValidator<SaveAccountMasterRequest>
{
    public SaveAccountMasterRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Enter a name.").MaximumLength(100);
        RuleFor(x => x.NameUr).MaximumLength(100);
        RuleFor(x => x.Code).MaximumLength(3);
        RuleFor(x => x.RatePkr).GreaterThanOrEqualTo(0).When(x => x.RatePkr.HasValue);
    }
}

/// <summary>Account Control: levels, sub account form options, Structure Designer audits and history, level migration and recode.</summary>
[ApiController]
[Route("api/accounts/control")]
[RequireModule(ErpModules.Accounts)]
public sealed class AccountControlController(AccountControlService control) : ControllerBase
{
    /// <summary>The settings; every page reads them (form options), so anyone who sees accounts may.</summary>
    [HttpGet]
    [HasPermission(Permissions.Accounts.View, Permissions.Parties.View, Permissions.Vouchers.Create)]
    public Task<AccountControlItem> Get(CancellationToken ct) => control.GetAsync(ct);

    [HttpPut]
    [HasPermission(Permissions.Accounts.Manage)]
    public async Task<AccountControlItem> Save(SaveAccountControlRequest b, CancellationToken ct)
    {
        await control.SaveAsync(new SaveAccountControlCommand(b.IsActive, b.UseMainGroup, b.UseGroup, b.MaxGroupDepth, b.RequireAllEnabledLevels,
            b.AllowDirectAccountUnderControl, b.UseAccountClass, b.ShowExtraDetails, b.UseCountry, b.UseCurrency, b.SalePersonLabel, b.MultiSalePerson,
            b.SalePersonControlIds, b.DayBookPrintBalance), ct);
        return await control.GetAsync(ct);
    }

    [HttpGet("summary")]
    [HasPermission(Permissions.Accounts.View)]
    public Task<StructureSummary> Summary(CancellationToken ct) => control.SummaryAsync(ct);

    [HttpGet("audit/hierarchy")]
    [HasPermission(Permissions.Accounts.View)]
    public Task<IReadOnlyList<AuditCheck>> HierarchyAudit(CancellationToken ct) => control.HierarchyAuditAsync(ct);

    [HttpGet("audit/postings")]
    [HasPermission(Permissions.Accounts.View)]
    public Task<IReadOnlyList<AuditCheck>> PostingAudit(CancellationToken ct) => control.PostingAuditAsync(ct);

    [HttpGet("history")]
    [HasPermission(Permissions.Accounts.View)]
    public Task<IReadOnlyList<ChangeHistoryItem>> History(CancellationToken ct) => control.HistoryAsync(ct);

    [HttpPost("migration/preview")]
    [HasPermission(Permissions.Accounts.Manage)]
    public Task<MigrationPreview> Preview(MigrationTarget body, CancellationToken ct) => control.PreviewAsync(body, ct);

    [HttpPost("migration/apply")]
    [HasPermission(Permissions.Accounts.Manage)]
    public Task<MigrationPreview> Apply(ApplyMigrationCommand body, CancellationToken ct) => control.ApplyAsync(body, ct);
}

/// <summary>Account types (classes), countries and currencies for the sub account form, with quick add.</summary>
[ApiController]
[Route("api/accounts/masters/{kind}")]
[RequireModule(ErpModules.Accounts)]
public sealed class AccountMastersController(AccountMastersService masters) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.Accounts.View, Permissions.Parties.View)]
    public Task<IReadOnlyList<AccountMasterItem>> List(AccountMasterKind kind, CancellationToken ct) => masters.ListAsync(kind, ct);

    [HttpPost]
    [HasPermission(Permissions.Accounts.Manage, Permissions.Parties.Manage)]
    public async Task<IActionResult> Create(AccountMasterKind kind, SaveAccountMasterRequest b, CancellationToken ct) =>
        StatusCode(201, await masters.GetAsync(kind, await masters.CreateAsync(kind, new SaveAccountMasterCommand(b.Name, b.NameUr, b.Code, b.RatePkr, b.IsActive), ct), ct));

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.Accounts.Manage)]
    public async Task<AccountMasterItem> Update(AccountMasterKind kind, Guid id, SaveAccountMasterRequest b, CancellationToken ct)
    {
        await masters.UpdateAsync(kind, id, new SaveAccountMasterCommand(b.Name, b.NameUr, b.Code, b.RatePkr, b.IsActive), ct);
        return await masters.GetAsync(kind, id, ct);
    }

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.Accounts.Manage)]
    public async Task<IActionResult> Delete(AccountMasterKind kind, Guid id, CancellationToken ct)
    {
        await masters.DeleteAsync(kind, id, ct);
        return NoContent();
    }
}

using EAS.PropertyERP.Api.Security;
using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Modules.Accounts.Chart;
using EAS.PropertyERP.Modules.Accounts.Parties;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace EAS.PropertyERP.Api.Modules.Accounts.Parties;

public record PartyProfileRequest(
    string Name, string? NameUr, string? ContactPerson, string? Phone, string? WhatsApp, string? Email, string? Cnic, string? Ntn, string? Strn,
    string? Address, string? City, decimal? CreditLimit, int? CreditDays, string? Notes, Guid? BranchId)
{
    public PartyProfile ToProfile() => new(Name, NameUr, ContactPerson, Phone, WhatsApp, Email, Cnic, Ntn, Strn, Address, City, CreditLimit, CreditDays, Notes, BranchId);
}

public sealed record CreatePartyRequest(
    PartyType Type, IReadOnlyList<PartyType>? Roles, PartyProfileRequest Profile, decimal OpeningBalance = 0, DateOnly? OpeningDate = null, Guid? HeadId = null,
    AccountDetails? Details = null);

public sealed record UpdatePartyRequest(IReadOnlyList<PartyType>? Roles, PartyProfileRequest Profile, bool IsActive = true, Guid? HeadId = null, AccountDetails? Details = null);

public sealed class PartyProfileRequestValidator : AbstractValidator<PartyProfileRequest>
{
    public PartyProfileRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Enter the name.").MaximumLength(150);
        RuleFor(x => x.NameUr).MaximumLength(150);
        RuleFor(x => x.ContactPerson).MaximumLength(150);
        RuleFor(x => x.Phone).MaximumLength(50);
        RuleFor(x => x.WhatsApp).MaximumLength(50);
        RuleFor(x => x.Email).MaximumLength(256).EmailAddress().WithMessage("Enter a valid email.").When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.Cnic).Matches(@"^\d{5}-?\d{7}-?\d$").WithMessage("CNIC is 13 digits, e.g. 35202-1234567-1.").When(x => !string.IsNullOrWhiteSpace(x.Cnic));
        RuleFor(x => x.Ntn).MaximumLength(20);
        RuleFor(x => x.Strn).MaximumLength(30);
        RuleFor(x => x.Address).MaximumLength(500);
        RuleFor(x => x.City).MaximumLength(100);
        RuleFor(x => x.CreditLimit).GreaterThanOrEqualTo(0).When(x => x.CreditLimit.HasValue);
        RuleFor(x => x.CreditDays).InclusiveBetween(0, 3650).When(x => x.CreditDays.HasValue);
        RuleFor(x => x.Notes).MaximumLength(2000);
    }
}

public sealed class CreatePartyRequestValidator : AbstractValidator<CreatePartyRequest>
{
    public CreatePartyRequestValidator()
    {
        RuleFor(x => x.Type).IsInEnum().WithMessage("Choose a type.");
        RuleForEach(x => x.Roles).IsInEnum();
        RuleFor(x => x.Profile).NotNull().SetValidator(new PartyProfileRequestValidator());
        RuleFor(x => x.OpeningBalance).InclusiveBetween(-9_999_999_999_999m, 9_999_999_999_999m);
    }
}

public sealed class UpdatePartyRequestValidator : AbstractValidator<UpdatePartyRequest>
{
    public UpdatePartyRequestValidator()
    {
        RuleForEach(x => x.Roles).IsInEnum();
        RuleFor(x => x.Profile).NotNull().SetValidator(new PartyProfileRequestValidator());
    }
}

/// <summary>ERP module 03 — customers, vendors, employees and other parties; each one is a ledger account.</summary>
[ApiController]
[Route("api/accounts/parties")]
[RequireModule(ErpModules.Accounts)]
public sealed class PartiesController(PartyService parties) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.Parties.View)]
    public Task<IReadOnlyList<PartyItem>> List([FromQuery] PartyType? role, CancellationToken ct) => parties.ListAsync(role, ct);

    /// <summary>Heads a party of this type can go under ("Local customers", "Export customers"…); the default first.</summary>
    [HttpGet("heads")]
    [HasPermission(Permissions.Parties.View)]
    public Task<IReadOnlyList<AccountHeadOption>> Heads([FromQuery] PartyType type, CancellationToken ct) => parties.HeadsAsync(type, ct);

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.Parties.View)]
    public Task<PartyItem> Get(Guid id, CancellationToken ct) => parties.GetAsync(id, ct);

    [HttpPost]
    [HasPermission(Permissions.Parties.Manage)]
    public async Task<IActionResult> Create(CreatePartyRequest body, CancellationToken ct) =>
        StatusCode(201, await parties.GetAsync(
            await parties.CreateAsync(new CreatePartyCommand(body.Type, body.Roles ?? [], body.Profile.ToProfile(), body.OpeningBalance, body.OpeningDate, body.HeadId, body.Details), ct), ct));

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.Parties.Manage)]
    public async Task<PartyItem> Update(Guid id, UpdatePartyRequest body, CancellationToken ct)
    {
        await parties.UpdateAsync(id, new UpdatePartyCommand(body.Roles ?? [], body.Profile.ToProfile(), body.IsActive, body.HeadId, body.Details), ct);
        return await parties.GetAsync(id, ct);
    }

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.Parties.Manage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await parties.DeleteAsync(id, ct);
        return NoContent();
    }
}

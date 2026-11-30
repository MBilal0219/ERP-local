using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Modules.Platform;
using FluentValidation;

namespace EAS.PropertyERP.Api.Controllers.Platform;

public sealed record TenantLimitsRequest(int? MaxPlazas, int? MaxUnits, int? MaxUsers, DateOnly? SupportExpiresOn, string? PlanCode)
{
    public TenantLimits ToLimits() => new(MaxPlazas, MaxUnits, MaxUsers, SupportExpiresOn, PlanCode);
}

public sealed record CreateTenantRequest(Guid OrganizationId, string Name, string Code, string OwnerEmail, string? OwnerFullName, TenantLimitsRequest? Limits,
    IReadOnlyList<string>? Modules = null, string? OwnerPassword = null);
public sealed record UpdateTenantRequest(Guid OrganizationId, string Name, TenantLimitsRequest? Limits);
public sealed record SuspendTenantRequest(string Reason);

public sealed record SaveOrganizationRequest(
    string Name, string? LegalName, string? ContactName, string? Email, string? Phone,
    string? Address, string? City, string? Country, string? TaxNumber, string? Notes)
{
    public SaveOrganizationCommand ToCommand() => new(Name, LegalName, ContactName, Email, Phone, Address, City, Country, TaxNumber, Notes);
}

public sealed class OrganizationListQuery
{
    public string? Search { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 50;
}

public sealed class TenantListQuery
{
    public string? Search { get; init; }
    public TenantStatus? Status { get; init; }
    public Guid? OrganizationId { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 50;
}

public sealed class PlatformAuditQuery
{
    public Guid? TenantId { get; init; }
    public string? Action { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 50;
}

public sealed class TenantLimitsRequestValidator : AbstractValidator<TenantLimitsRequest>
{
    public TenantLimitsRequestValidator()
    {
        RuleFor(x => x.MaxPlazas).GreaterThan(0).When(x => x.MaxPlazas.HasValue);
        RuleFor(x => x.MaxUnits).GreaterThan(0).When(x => x.MaxUnits.HasValue);
        RuleFor(x => x.MaxUsers).GreaterThan(0).When(x => x.MaxUsers.HasValue);
        RuleFor(x => x.PlanCode).MaximumLength(64);
    }
}

public sealed class CreateTenantRequestValidator : AbstractValidator<CreateTenantRequest>
{
    public CreateTenantRequestValidator()
    {
        RuleFor(x => x.OrganizationId).NotEmpty().WithMessage("Choose an organization.");
        RuleFor(x => x.Name).NotEmpty().WithMessage("Enter the tenant name.").MaximumLength(200);
        RuleFor(x => x.Code).NotEmpty().WithMessage("Enter a short code.").Matches("^(?=.{3,64}$)[a-z0-9]+(-[a-z0-9]+)*$")
            .WithMessage("3–64 lowercase letters, digits or single hyphens (e.g. malik-group).");
        RuleFor(x => x.OwnerEmail).NotEmpty().WithMessage("Enter the owner's email.").EmailAddress().MaximumLength(256);
        RuleFor(x => x.OwnerFullName).MaximumLength(200);
        RuleFor(x => x.OwnerPassword).MinimumLength(10).WithMessage("Use at least 10 characters.").MaximumLength(200).When(x => x.OwnerPassword is not null);
        RuleFor(x => x.Limits!).SetValidator(new TenantLimitsRequestValidator()).When(x => x.Limits is not null);
    }
}

public sealed class UpdateTenantRequestValidator : AbstractValidator<UpdateTenantRequest>
{
    public UpdateTenantRequestValidator()
    {
        RuleFor(x => x.OrganizationId).NotEmpty().WithMessage("Choose an organization.");
        RuleFor(x => x.Name).NotEmpty().WithMessage("Enter the tenant name.").MaximumLength(200);
        RuleFor(x => x.Limits!).SetValidator(new TenantLimitsRequestValidator()).When(x => x.Limits is not null);
    }
}

public sealed class SaveOrganizationRequestValidator : AbstractValidator<SaveOrganizationRequest>
{
    public SaveOrganizationRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Enter the organization name.").MaximumLength(200);
        RuleFor(x => x.LegalName).MaximumLength(200);
        RuleFor(x => x.ContactName).MaximumLength(200);
        RuleFor(x => x.Email).MaximumLength(256).EmailAddress().WithMessage("Enter a valid email.").When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.Phone).MaximumLength(50);
        RuleFor(x => x.Address).MaximumLength(500);
        RuleFor(x => x.City).MaximumLength(100);
        RuleFor(x => x.Country).MaximumLength(100);
        RuleFor(x => x.TaxNumber).MaximumLength(50);
        RuleFor(x => x.Notes).MaximumLength(2000);
    }
}

public sealed class SuspendTenantRequestValidator : AbstractValidator<SuspendTenantRequest>
{
    public SuspendTenantRequestValidator() => RuleFor(x => x.Reason).NotEmpty().WithMessage("Enter a reason.").MaximumLength(500);
}

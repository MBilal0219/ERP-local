using EAS.PropertyERP.Core.Tenancy;

namespace EAS.PropertyERP.Modules.Platform;

public sealed record TenantLimits(int? MaxPlazas, int? MaxUnits, int? MaxUsers, DateOnly? SupportExpiresOn, string? PlanCode);

public sealed record CreateTenantCommand(Guid OrganizationId, string Name, string Code, string OwnerEmail, string? OwnerFullName, TenantLimits Limits,
    IReadOnlyList<string>? Modules = null,
    /// <summary>Null = invite the owner by email; set = create the owner's login with this password (D11).</summary>
    string? OwnerPassword = null);

public sealed record UpdateTenantCommand(Guid OrganizationId, string Name, TenantLimits Limits);

/// <summary>Platform list/detail rows — counts only, never business records (M01 §8.6).</summary>
public sealed record TenantListItem(
    Guid Id,
    string Name,
    string Code,
    Guid OrganizationId,
    string? OrganizationName,
    TenantStatus Status,
    string? OwnerEmail,
    int ActiveUsers,
    int InvitedUsers,
    int? Plazas,
    int? Units,
    DateOnly? SupportExpiresOn,
    DateTimeOffset CreatedAt);

public sealed record TenantOwner(Guid UserId, string Email, string FullName, string Status);

public sealed record TenantDetails(
    Guid Id,
    string Name,
    string Code,
    Guid OrganizationId,
    string? OrganizationName,
    TenantStatus Status,
    string? SuspensionReason,
    int? MaxPlazas,
    int? MaxUnits,
    int? MaxUsers,
    DateOnly? SupportExpiresOn,
    string? PlanCode,
    DateTimeOffset CreatedAt,
    TenantOwner? Owner,
    int ActiveUsers,
    int InvitedUsers,
    int DeactivatedUsers,
    int Roles,
    int? Plazas,
    int? Units,
    bool ReceivesNewModules);

/// <summary>Contact and identification details of a customer company. Name is unique among live organizations.</summary>
public sealed record SaveOrganizationCommand(
    string Name,
    string? LegalName,
    string? ContactName,
    string? Email,
    string? Phone,
    string? Address,
    string? City,
    string? Country,
    string? TaxNumber,
    string? Notes);

public sealed record OrganizationListItem(
    Guid Id,
    string Name,
    string? ContactName,
    string? Email,
    string? Phone,
    string? City,
    int Tenants,
    DateTimeOffset CreatedAt);

public sealed record OrganizationTenant(Guid Id, string Name, string Code, TenantStatus Status);

public sealed record OrganizationDetails(
    Guid Id,
    string Name,
    string? LegalName,
    string? ContactName,
    string? Email,
    string? Phone,
    string? Address,
    string? City,
    string? Country,
    string? TaxNumber,
    string? Notes,
    DateTimeOffset CreatedAt,
    IReadOnlyList<OrganizationTenant> Tenants);

public sealed record PlatformAuditItem(
    Guid Id,
    DateTimeOffset At,
    string Action,
    Guid? TenantId,
    string? TenantName,
    Guid? UserId,
    string? UserEmail,
    string? EntityType,
    Guid? EntityId,
    string? Ip,
    string? ChangesJson);

public static class PlatformErrors
{
    public const string TenantNotFound = "tenant_not_found";
    public const string TenantCodeTaken = "tenant_code_taken";
    public const string TenantCodeInvalid = "tenant_code_invalid";
    public const string OwnerAlreadyActive = "owner_already_active";
    public const string OwnerNotActivated = "owner_not_activated";
    public const string AlreadySuspended = "already_suspended";
    public const string NotSuspended = "not_suspended";
    public const string OrganizationNotFound = "organization_not_found";
    public const string OrganizationNameTaken = "organization_name_taken";
    public const string ModuleNotAvailable = "module_not_available";
    public const string OrganizationInUse = "organization_in_use";
}

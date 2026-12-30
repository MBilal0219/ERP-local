namespace EAS.PropertyERP.Core.Tenancy;

/// <summary>
/// An isolated workspace (the "bubble") of a customer <see cref="Organization"/>. Global table, not tenant-filtered.
/// Deleted = soft delete: Status Closed + DeletedAt, so members are locked out and the row disappears from platform lists.
/// </summary>
public class Tenant
{
    public Guid Id { get; set; }
    public Guid OrganizationId { get; set; }
    public string Name { get; set; } = default!;
    public string Code { get; set; } = default!;
    public TenantStatus Status { get; set; }
    public int? MaxUsers { get; set; }
    public DateOnly? SupportExpiresOn { get; set; }
    public string? PlanCode { get; set; }
    public bool AllowSupportAccess { get; set; }
    public DateTimeOffset? SupportAccessUntil { get; set; }

    /// <summary>
    /// EAS's own testing tenant: every available module is switched on for it, and every module that becomes available
    /// later is switched on at the next start. A module the super admin switches off by hand stays off.
    /// </summary>
    public bool ReceivesNewModules { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
    public string? SuspensionReason { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid? DeletedByUserId { get; set; }
}

/// <summary>Links a login (AppUser) to a tenant. Global table. Unique (TenantId, UserId); one owner per tenant.</summary>
public class TenantMembership
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    public bool IsOwner { get; set; }
    public bool IsActive { get; set; }
    public DateTimeOffset JoinedAt { get; set; }
    /// <summary>When this member last opened the bell: its badge counts only unread lines that came after.</summary>
    public DateTimeOffset? BellSeenAt { get; set; }
    public DateTimeOffset? DeactivatedAt { get; set; }
}

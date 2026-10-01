namespace EAS.PropertyERP.Core.Tenancy;

/// <summary>
/// A customer company EAS does business with (platform master record, managed by super admins only).
/// Owns one or more tenants (workspaces). Global table, not tenant-filtered; never exposed to tenant sessions.
/// Deleted = soft delete (DeletedAt); blocked while it still has live tenants.
/// </summary>
public class Organization
{
    public Guid Id { get; set; }
    public string Name { get; set; } = default!;
    public string? LegalName { get; set; }
    public string? ContactName { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string? City { get; set; }
    public string? Country { get; set; }
    public string? TaxNumber { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid? DeletedByUserId { get; set; }
}

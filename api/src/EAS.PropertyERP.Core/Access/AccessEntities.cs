using EAS.PropertyERP.Core.Tenancy;

namespace EAS.PropertyERP.Core.Access;

/// <summary>Global permission catalog row (synced from Permissions.All at startup).</summary>
public class Permission
{
    public string Code { get; set; } = default!;
    public string Module { get; set; } = default!;
    public string Description { get; set; } = default!;
}

/// <summary>Tenant-owned role. Unique (TenantId, NormalizedName). System roles: name locked, cannot be deleted.</summary>
public class Role : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Name { get; set; } = default!;
    public string NormalizedName { get; set; } = default!;
    public string? Description { get; set; }
    public bool IsSystem { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class RolePermission : ITenantOwned
{
    public Guid TenantId { get; set; }
    public Guid RoleId { get; set; }
    public string PermissionCode { get; set; } = default!;
}

public class UserRole : ITenantOwned
{
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    public Guid RoleId { get; set; }
}

/// <summary>Plaza scope (created now, enforced from M04). No rows = access to all plazas.</summary>
/// <summary>Grant adds a permission the user's roles lack; Deny takes one away (and wins over every role).</summary>
public enum PermissionEffect
{
    Grant = 1,
    Deny = 2,
}

/// <summary>
/// One permission changed for one user on top of their roles (ERP module 02b): effective = roles ∪ Grant − Deny.
/// A permission whose module is off stays off, Grant or not. Not used for the owner, who always has everything.
/// </summary>
public class UserPermissionOverride : ITenantOwned
{
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    public string PermissionCode { get; set; } = default!;
    public PermissionEffect Effect { get; set; }
    public Guid SetBy { get; set; }
    public DateTimeOffset SetAt { get; set; }
}

public class UserPlazaAccess : ITenantOwned
{
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    public Guid PlazaId { get; set; }
}

public static class SystemRoles
{
    public const string Owner = "Owner";
    public const string Admin = "Admin";
    public const string Viewer = "Viewer";

    public static readonly string[] All = [Owner, Admin, Viewer];

    public static string Normalize(string name) => name.Trim().ToUpperInvariant();
}

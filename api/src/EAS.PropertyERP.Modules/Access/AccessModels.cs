namespace EAS.PropertyERP.Modules.Access;

public sealed record RoleRef(Guid Id, string Name);

/// <summary>Status: Active | Invited (never accepted) | Deactivated.</summary>
public sealed record UserListItem(
    Guid Id,
    string FullName,
    string Email,
    bool IsOwner,
    string Status,
    IReadOnlyList<RoleRef> Roles,
    IReadOnlyList<string> Branches,
    DateTimeOffset? LastLoginAt,
    DateTimeOffset JoinedAt);

public sealed record InviteUserCommand(string Email, string? FullName, IReadOnlyList<Guid> RoleIds, IReadOnlyList<Guid>? BranchIds = null);

/// <summary>D11: a login created directly with a password typed by the administrator.</summary>
public sealed record CreateUserCommand(string Email, string FullName, string Password, IReadOnlyList<Guid> RoleIds, IReadOnlyList<Guid>? BranchIds = null);

public sealed record RoleDetails(
    Guid Id,
    string Name,
    string? Description,
    bool IsSystem,
    bool IsOwnerRole,
    IReadOnlyList<string> Permissions,
    int UserCount);

public sealed record SaveRoleCommand(string Name, string? Description, IReadOnlyList<string> Permissions);

public sealed record PermissionItem(string Code, string Action, string Description);
public sealed record PermissionGroup(string Module, IReadOnlyList<PermissionItem> Permissions);

public sealed record AuditQuery(Guid? UserId, string? Action, DateTimeOffset? From, DateTimeOffset? To, int Page = 1, int PageSize = 50, Guid? EntityId = null);

public sealed record AuditItem(
    Guid Id,
    DateTimeOffset At,
    string Action,
    string? EntityType,
    Guid? EntityId,
    Guid? UserId,
    string? UserName,
    string? UserEmail,
    string? Ip,
    string? ChangesJson);

public static class UserStatus
{
    public const string Active = "Active";
    public const string Invited = "Invited";
    public const string Deactivated = "Deactivated";

    public static string Of(bool isActive, DateTimeOffset? deactivatedAt) =>
        isActive ? Active : deactivatedAt is null ? Invited : Deactivated;
}

public static class AccessErrors
{
    public const string UserNotFound = "user_not_found";
    public const string RoleNotFound = "role_not_found";
    public const string RoleInvalid = "role_invalid";
    public const string RoleNameTaken = "role_name_taken";
    public const string RoleInUse = "role_in_use";
    public const string SystemRoleLocked = "system_role_locked";
    public const string OwnerRoleLocked = "owner_role_locked";
    public const string OwnerRolesLocked = "owner_roles_locked";
    public const string PermissionUnknown = "permission_unknown";
    public const string MaxUsersReached = "max_users_reached";
    public const string CannotDeactivateOwner = "cannot_deactivate_owner";
    public const string CannotDeactivateSelf = "cannot_deactivate_self";
    public const string CannotRemoveOwner = "cannot_remove_owner";
    public const string CannotRemoveSelf = "cannot_remove_self";
    public const string NotDeactivated = "not_deactivated";
    public const string NotInvited = "not_invited";
}

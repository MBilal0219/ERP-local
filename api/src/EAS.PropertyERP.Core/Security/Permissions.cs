using EAS.PropertyERP.Core.Modules;

namespace EAS.PropertyERP.Core.Security;

/// <param name="ErpModule">The module it belongs to (ErpModules code): granted only while that module is on. Null = always available.</param>
public sealed record PermissionDefinition(string Code, string Module, string Description, string? ErpModule = null)
{
    public string Action => Code[(Code.IndexOf('.') + 1)..];
}

/// <summary>
/// Permission catalog (M03 §4). Convention "{Module}.{Action}"; actions: View, Create, Edit, Delete, Manage, Post, Approve, Export.
/// Code checks permissions, never role names. New modules append here; startup sync writes the catalog to the
/// Permissions table and backfills the Admin/Viewer system roles of every tenant with the NEW codes only.
/// </summary>
public static class Permissions
{
    public static class Users
    {
        public const string View = "Users.View";
        public const string Manage = "Users.Manage";
    }

    public static class Roles
    {
        public const string View = "Roles.View";
        public const string Manage = "Roles.Manage";
    }

    public static class Branches
    {
        public const string View = "Branches.View";
        public const string Manage = "Branches.Manage";
        /// <summary>Special right: reach every branch without being assigned to it.</summary>
        public const string ViewAll = "Branches.ViewAll";
    }

    public static class Plazas
    {
        public const string View = "Plazas.View";
        public const string Manage = "Plazas.Manage";
    }

    public static class Settings
    {
        public const string Manage = "Settings.Manage";
    }

    public static class Audit
    {
        public const string View = "Audit.View";
    }

    public static IReadOnlyList<PermissionDefinition> All { get; } =
    [
        new(Users.View, "Users", "See the users of this organization"),
        new(Users.Manage, "Users", "Invite users, change their roles, deactivate and reactivate them"),
        new(Roles.View, "Roles", "See roles and their permissions"),
        new(Roles.Manage, "Roles", "Create, edit and delete roles"),
        new(Branches.View, "Branches", "See the branches of this organization"),
        new(Branches.Manage, "Branches", "Create, edit and close branches"),
        new(Branches.ViewAll, "Branches", "Work in every branch without being assigned to it"),
        new(Plazas.View, "Plazas", "See plazas and their shops / units", ErpModules.Property),
        new(Plazas.Manage, "Plazas", "Create, edit and delete plazas and their shops / units", ErpModules.Property),
        new(Settings.Manage, "Settings", "Change organization settings"),
        new(Audit.View, "Audit", "See the audit log"),
    ];

    private static readonly Dictionary<string, PermissionDefinition> ByCode = All.ToDictionary(p => p.Code);

    public static PermissionDefinition? Find(string code) => ByCode.GetValueOrDefault(code);
    public static bool Exists(string code) => ByCode.ContainsKey(code);

    /// <summary>False while the permission's module is off: nobody holds it, not even the owner (ERP module 02 §2).</summary>
    public static bool IsAvailable(string code, IReadOnlySet<string> enabledModules) =>
        Find(code) is { } p && (p.ErpModule is null || enabledModules.Contains(p.ErpModule));

    /// <summary>System role defaults (M03 §4): Admin = everything in the catalog, Viewer = every *.View.</summary>
    public static IEnumerable<string> AdminDefaults => All.Select(p => p.Code);
    public static IEnumerable<string> ViewerDefaults => All.Where(p => p.Action == "View").Select(p => p.Code);
}

/// <summary>Server-side permission resolution (never from the JWT). Cached, invalidated on role/membership change.</summary>
public interface IPermissionService
{
    Task<IReadOnlySet<string>> GetAsync(Guid tenantId, Guid userId, CancellationToken ct = default);
    Task<bool> HasAsync(Guid tenantId, Guid userId, string permission, CancellationToken ct = default);
    void InvalidateUser(Guid tenantId, Guid userId);
    void InvalidateTenant(Guid tenantId);
}

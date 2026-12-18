using EAS.PropertyERP.Core.Access;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Access;

/// <summary>Roles of the current tenant (M03 §6): system names locked, Owner not editable, assigned roles not deletable.</summary>
public sealed class RoleService(
    AppDbContext db, ITenantContext tenant, ITenantModules modules, IPermissionService permissions, IAuditLogger audit, IClock clock)
{
    private static readonly string OwnerKey = SystemRoles.Normalize(SystemRoles.Owner);
    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid ActorId => tenant.UserId ?? Guid.Empty;

    public async Task<IReadOnlyList<RoleDetails>> ListAsync(CancellationToken ct = default)
    {
        var roles = await db.Roles.OrderByDescending(r => r.IsSystem).ThenBy(r => r.Name).ToListAsync(ct);
        var codes = await db.RolePermissions.GroupBy(rp => rp.RoleId)
            .Select(g => new { g.Key, Codes = g.Select(x => x.PermissionCode).ToList() }).ToDictionaryAsync(x => x.Key, x => x.Codes, ct);
        var counts = await db.UserRoles.GroupBy(ur => ur.RoleId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        return roles.Select(r => Map(r, codes.GetValueOrDefault(r.Id, []), counts.GetValueOrDefault(r.Id))).ToList();
    }

    public async Task<RoleDetails> GetAsync(Guid id, CancellationToken ct = default)
    {
        var role = await FindAsync(id, ct);
        return Map(role, await CodesAsync(id, ct), await db.UserRoles.CountAsync(ur => ur.RoleId == id, ct));
    }

    public async Task<RoleDetails> CreateAsync(SaveRoleCommand command, CancellationToken ct = default)
    {
        var name = command.Name.Trim();
        await EnsureNameFreeAsync(name, null, ct);
        var codes = await ValidCodesAsync(command.Permissions, [], ct);

        var role = new Role
        {
            Id = Uuid.New(), Name = name, NormalizedName = SystemRoles.Normalize(name),
            Description = command.Description?.Trim(), CreatedAt = clock.UtcNow,
        };
        db.Roles.Add(role);
        foreach (var code in codes) db.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionCode = code });
        await db.SaveChangesAsync(ct);

        await audit.WriteAsync(new AuditEntry(AuditActions.RoleCreated, TenantId, ActorId, "Role", role.Id, new { name, permissions = codes }), ct);
        return Map(role, codes, 0);
    }

    public async Task<RoleDetails> UpdateAsync(Guid id, SaveRoleCommand command, CancellationToken ct = default)
    {
        var role = await FindAsync(id, ct);
        var name = command.Name.Trim();
        var beforeCodes = await CodesAsync(id, ct);
        var codes = await ValidCodesAsync(command.Permissions, beforeCodes, ct);
        var before = new { role.Name, role.Description, permissions = beforeCodes };

        if (role.IsSystem && role.NormalizedName == OwnerKey)
            throw ProblemException.BadRequest(AccessErrors.OwnerRoleLocked, "The Owner role always has every permission and cannot be edited.");
        if (role.IsSystem && SystemRoles.Normalize(name) != role.NormalizedName)
            throw ProblemException.BadRequest(AccessErrors.SystemRoleLocked, "System role names cannot be changed.");
        if (!role.IsSystem) await EnsureNameFreeAsync(name, id, ct);

        role.Name = role.IsSystem ? role.Name : name;
        role.NormalizedName = SystemRoles.Normalize(role.Name);
        role.Description = command.Description?.Trim();
        db.RolePermissions.RemoveRange(await db.RolePermissions.Where(rp => rp.RoleId == id && !codes.Contains(rp.PermissionCode)).ToListAsync(ct));
        foreach (var code in codes.Except(beforeCodes)) db.RolePermissions.Add(new RolePermission { RoleId = id, PermissionCode = code });
        await db.SaveChangesAsync(ct);

        permissions.InvalidateTenant(TenantId);
        await audit.WriteAsync(new AuditEntry(AuditActions.RoleUpdated, TenantId, ActorId, "Role", id,
            new { before, after = new { role.Name, role.Description, permissions = codes } }), ct);
        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var role = await FindAsync(id, ct);
        if (role.IsSystem) throw ProblemException.BadRequest(AccessErrors.SystemRoleLocked, "System roles cannot be deleted.");
        var assigned = await db.UserRoles.CountAsync(ur => ur.RoleId == id, ct);
        if (assigned > 0)
            throw new ProblemException(409, AccessErrors.RoleInUse, $"This role is assigned to {assigned} user(s). Reassign them first.");

        var codes = await CodesAsync(id, ct);
        db.RolePermissions.RemoveRange(await db.RolePermissions.Where(rp => rp.RoleId == id).ToListAsync(ct));
        db.MenuLayouts.RemoveRange(await db.MenuLayouts.Where(l => l.RoleId == id).ToListAsync(ct));   // its own sidebar, if any
        db.Roles.Remove(role);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.RoleDeleted, TenantId, ActorId, "Role", id, new { role.Name, permissions = codes }), ct);
    }

    /// <summary>Permissions a role of this tenant can hold: the core ones plus those of the modules that are on.</summary>
    public async Task<IReadOnlyList<PermissionGroup>> CatalogAsync(CancellationToken ct = default)
    {
        var enabled = await modules.EnabledAsync(TenantId, ct);
        return Permissions.All.Where(p => Permissions.IsAvailable(p.Code, enabled)).GroupBy(p => p.Module)
            .Select(g => new PermissionGroup(g.Key, g.Select(p => new PermissionItem(p.Code, p.Action, p.Description)).ToList()))
            .ToList();
    }

    private async Task<Role> FindAsync(Guid id, CancellationToken ct) =>
        await db.Roles.FirstOrDefaultAsync(r => r.Id == id, ct) ?? throw ProblemException.NotFound(AccessErrors.RoleNotFound, "Role not found.");

    private Task<List<string>> CodesAsync(Guid roleId, CancellationToken ct) =>
        db.RolePermissions.Where(rp => rp.RoleId == roleId).Select(rp => rp.PermissionCode).OrderBy(c => c).ToListAsync(ct);

    private async Task EnsureNameFreeAsync(string name, Guid? exceptId, CancellationToken ct)
    {
        var normalized = SystemRoles.Normalize(name);
        if (await db.Roles.AnyAsync(r => r.NormalizedName == normalized && r.Id != exceptId, ct))
            throw new ProblemException(409, AccessErrors.RoleNameTaken, "A role with this name already exists.");
    }

    /// <summary>
    /// Only permissions of enabled modules can be chosen. Ones the role already holds for a module that is off are kept
    /// untouched (hidden in the editor), so switching the module back on restores the role.
    /// </summary>
    private async Task<List<string>> ValidCodesAsync(IReadOnlyList<string> codes, IReadOnlyList<string> current, CancellationToken ct)
    {
        var unknown = codes.Where(c => !Permissions.Exists(c)).ToList();
        if (unknown.Count > 0) throw ProblemException.BadRequest(AccessErrors.PermissionUnknown, $"Unknown permission: {unknown[0]}.");
        var enabled = await modules.EnabledAsync(TenantId, ct);
        var off = codes.Except(current).FirstOrDefault(c => !Permissions.IsAvailable(c, enabled));
        if (off is not null) throw ProblemException.BadRequest(AccessErrors.PermissionUnknown, $"This permission's module is not switched on: {off}.");
        var kept = current.Where(c => Permissions.Exists(c) && !Permissions.IsAvailable(c, enabled));
        return codes.Concat(kept).Distinct().Order().ToList();
    }

    private static RoleDetails Map(Role r, IReadOnlyList<string> codes, int users) =>
        new(r.Id, r.Name, r.Description, r.IsSystem, r.IsSystem && r.NormalizedName == OwnerKey, codes, users);
}

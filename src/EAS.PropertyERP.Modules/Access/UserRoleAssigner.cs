using EAS.PropertyERP.Core.Access;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Access;

/// <summary>UserRoles of the current tenant. Other tenants' roles are invisible (named filter + RLS) → "not found".</summary>
public sealed class UserRoleAssigner(AppDbContext db)
{
    /// <summary>All ids must be roles of this tenant; the Owner role is never assignable (ownership is a membership flag).</summary>
    public async Task<IReadOnlyList<Guid>> ValidateAssignableAsync(IReadOnlyList<Guid> roleIds, CancellationToken ct)
    {
        var distinct = roleIds.Distinct().ToList();
        var found = await db.Roles.Where(r => distinct.Contains(r.Id)).Select(r => new { r.Id, r.NormalizedName, r.IsSystem }).ToListAsync(ct);
        if (found.Count != distinct.Count)
            throw ProblemException.BadRequest(AccessErrors.RoleInvalid, "One or more roles do not exist.");
        if (found.Any(r => r.IsSystem && r.NormalizedName == SystemRoles.Normalize(SystemRoles.Owner)))
            throw ProblemException.BadRequest(AccessErrors.RoleInvalid, "The Owner role cannot be assigned. Use ownership transfer instead.");
        return distinct;
    }

    public async Task ReplaceAsync(Guid userId, IReadOnlyList<Guid> roleIds, CancellationToken ct)
    {
        var existing = await db.UserRoles.Where(ur => ur.UserId == userId).ToListAsync(ct);
        db.UserRoles.RemoveRange(existing.Where(ur => !roleIds.Contains(ur.RoleId)));
        foreach (var roleId in roleIds.Where(id => existing.All(ur => ur.RoleId != id)))
            db.UserRoles.Add(new UserRole { UserId = userId, RoleId = roleId });
        await db.SaveChangesAsync(ct);
    }

    public async Task<Dictionary<Guid, IReadOnlyList<RoleRef>>> RolesOfAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct)
    {
        var rows = await (
                from ur in db.UserRoles
                join r in db.Roles on new { ur.TenantId, ur.RoleId } equals new { r.TenantId, RoleId = r.Id }
                where userIds.Contains(ur.UserId)
                orderby r.Name
                select new { ur.UserId, r.Id, r.Name })
            .ToListAsync(ct);
        return rows.GroupBy(x => x.UserId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<RoleRef>)g.Select(x => new RoleRef(x.Id, x.Name)).ToList());
    }

    public async Task<List<string>> NamesAsync(IReadOnlyList<Guid> roleIds, CancellationToken ct) =>
        await db.Roles.Where(r => roleIds.Contains(r.Id)).OrderBy(r => r.Name).Select(r => r.Name).ToListAsync(ct);
}

using EAS.PropertyERP.Core.Access;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Navigation;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Navigation;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Access;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Navigation;

public sealed record UserMenuRole(Guid Id, string Name, bool HasOwn);

/// <param name="Roles">The person's roles; "Sidebar from" picks one when there are several.</param>
/// <param name="BaseRoleId">The role whose own sidebar the person starts from; null = the company's.</param>
/// <param name="Base">That published sidebar, before the person's changes.</param>
/// <param name="Pages">Pages the person may open (what "Add a page" offers).</param>
/// <param name="Result">The sidebar the person sees now.</param>
public sealed record UserMenu(
    Guid UserId, bool IsOwner, IReadOnlyList<UserMenuRole> Roles, Guid? MenuRoleId, Guid? BaseRoleId, MenuLayout Base,
    UserMenuChanges Changes, IReadOnlyList<MenuCatalogPage> Pages, IReadOnlyList<MenuSectionView> Result);

/// <summary>
/// One person's sidebar (ERP module 02b step 4): which role's sidebar they get and pages hidden or added for them. Only the
/// differences are stored, so later changes to the role's sidebar still reach them. Open sessions follow at once (me.changed).
/// </summary>
public sealed class UserMenuService(
    AppDbContext db, ITenantContext tenant, ITenantModules modules, IPermissionService permissions, IAuditLogger audit, IClock clock)
{
    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid ActorId => tenant.UserId ?? Guid.Empty;

    public async Task<UserMenu> GetAsync(Guid userId, CancellationToken ct = default)
    {
        var membership = await MembershipAsync(userId, ct);
        var b = await MenuLayouts.BaseForUserAsync(db, userId, ct);
        var changes = UserMenuChanges.Deserialize(b.Settings?.ChangesJson);
        var granted = await permissions.GetAsync(TenantId, userId, ct);
        bool CanOpen(string? p) => p is null || granted.Contains(p);

        var enabled = await modules.EnabledAsync(TenantId, ct);
        var ownLayouts = await db.MenuLayouts.AsNoTracking().Where(l => l.RoleId != null && l.PublishedJson != null)
            .Select(l => l.RoleId!.Value).ToListAsync(ct);
        var roles = await (
                from ur in db.UserRoles.AsNoTracking()
                join r in db.Roles on ur.RoleId equals r.Id
                where ur.UserId == userId
                orderby r.Name
                select new { r.Id, r.Name })
            .ToListAsync(ct);

        return new UserMenu(
            userId,
            membership.IsOwner,
            roles.Select(r => new UserMenuRole(r.Id, r.Name, ownLayouts.Contains(r.Id))).ToList(),
            b.Settings?.MenuRoleId,
            b.RoleId,
            b.Layout,
            changes,
            MenuCatalog.Pages
                .Where(p => CanOpen(p.Permission) && (p.Permission is null || Permissions.IsAvailable(p.Permission, enabled)))
                .Select(p => new MenuCatalogPage(p.Key, p.Label, p.Icon, p.Route, p.Permission, MenuDesignService.ModuleName(p)))
                .ToList(),
            MenuResolver.Resolve(changes.ApplyTo(b.Layout), CanOpen));
    }

    /// <summary>Replaces the person's sidebar settings. No role picked and no changes = back to the role's sidebar (row removed).</summary>
    public async Task<UserMenu> SetAsync(Guid userId, Guid? menuRoleId, UserMenuChanges changes, CancellationToken ct = default)
    {
        var membership = await MembershipAsync(userId, ct);
        if (membership.IsOwner)
            throw ProblemException.BadRequest(AccessErrors.OwnerRolesLocked, "The owner's sidebar cannot be changed here.");
        changes = new UserMenuChanges(changes.Hide ?? [], changes.Add ?? []);
        if (changes.Problem() is { } problem) throw ProblemException.BadRequest(MenuErrors.Invalid, problem);
        if (menuRoleId is { } rid && !await db.UserRoles.AnyAsync(ur => ur.UserId == userId && ur.RoleId == rid, ct))
            throw ProblemException.BadRequest(AccessErrors.RoleInvalid, "The sidebar can only come from one of this person's roles.");

        var row = await db.UserMenuSettings.FirstOrDefaultAsync(s => s.UserId == userId, ct);
        var before = new { menuRoleId = row?.MenuRoleId, changes = UserMenuChanges.Deserialize(row?.ChangesJson) };
        var json = UserMenuChanges.Serialize(changes);
        if (menuRoleId is null && changes.IsEmpty)
        {
            if (row is not null) db.UserMenuSettings.Remove(row);
        }
        else
        {
            if (row is null)
            {
                row = new UserMenuSettings { UserId = userId };
                db.UserMenuSettings.Add(row);
            }
            if (row.MenuRoleId != menuRoleId || row.ChangesJson != json)
            {
                row.MenuRoleId = menuRoleId;
                row.ChangesJson = json;
                row.UpdatedAt = clock.UtcNow;
                row.UpdatedBy = ActorId;
            }
        }

        if (db.ChangeTracker.HasChanges())
        {
            await db.SaveChangesAsync(ct);
            await audit.WriteAsync(new AuditEntry(AuditActions.UserMenuChanged, TenantId, ActorId, "User", userId,
                new { before, after = new { menuRoleId, changes } }), ct);
        }
        return await GetAsync(userId, ct);
    }

    private async Task<TenantMembership> MembershipAsync(Guid userId, CancellationToken ct) =>
        await db.TenantMemberships.FirstOrDefaultAsync(m => m.TenantId == TenantId && m.UserId == userId, ct)
        ?? throw ProblemException.NotFound(AccessErrors.UserNotFound, "User not found.");
}

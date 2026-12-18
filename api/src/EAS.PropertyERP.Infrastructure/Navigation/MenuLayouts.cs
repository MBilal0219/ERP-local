using EAS.PropertyERP.Core.Navigation;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Infrastructure.Navigation;

/// <param name="RoleId">The role whose own sidebar is used; null = the company's (or the default).</param>
/// <param name="Settings">The person's "Sidebar from" and changes, if any.</param>
public sealed record UserMenuBase(MenuLayout Layout, Guid? RoleId, UserMenuSettings? Settings);

/// <summary>Which published sidebar a user gets (ERP module 02b): their role's own, else the company's, else the code default.</summary>
public static class MenuLayouts
{
    /// <summary>The layout one member of the request's tenant gets: <see cref="BaseForUserAsync"/> plus their own changes.</summary>
    public static async Task<MenuLayout> ForUserAsync(AppDbContext db, Guid userId, CancellationToken ct)
    {
        var b = await BaseForUserAsync(db, userId, ct);
        return UserMenuChanges.Deserialize(b.Settings?.ChangesJson).ApplyTo(b.Layout);
    }

    /// <summary>
    /// The published sidebar a member starts from, before their own changes: the "Sidebar from" role's own sidebar when they
    /// picked one of their roles (that role without its own = the company's); otherwise their role first by name that has its
    /// own; else the company's; else the code default.
    /// </summary>
    public static async Task<UserMenuBase> BaseForUserAsync(AppDbContext db, Guid userId, CancellationToken ct)
    {
        var settings = await db.UserMenuSettings.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == userId, ct);
        var rows = await (
                from l in db.MenuLayouts.AsNoTracking()
                where l.PublishedJson != null
                      && (l.RoleId == null || db.UserRoles.Any(ur => ur.UserId == userId && ur.RoleId == l.RoleId))
                join r in db.Roles on l.RoleId equals r.Id into roles
                from r in roles.DefaultIfEmpty()
                select new { l.RoleId, l.PublishedJson, RoleName = r == null ? null : r.Name })
            .ToListAsync(ct);

        var own = rows.Where(x => x.RoleId != null).OrderBy(x => x.RoleName).ToList();
        var picked = settings?.MenuRoleId is { } pick
                     && await db.UserRoles.AnyAsync(ur => ur.UserId == userId && ur.RoleId == pick, ct);
        var chosen = (picked ? own.FirstOrDefault(x => x.RoleId == settings!.MenuRoleId) : own.FirstOrDefault())
                     ?? rows.FirstOrDefault(x => x.RoleId == null);
        var layout = MenuLayoutRules.Deserialize(chosen?.PublishedJson) ?? MenuCatalog.DefaultLayout;
        return new UserMenuBase(layout, chosen?.RoleId, settings);
    }

    /// <summary>The company's published sidebar, or the code default: what a role without its own starts from.</summary>
    public static async Task<MenuLayout> CompanyAsync(AppDbContext db, CancellationToken ct)
    {
        var json = await db.MenuLayouts.AsNoTracking().Where(l => l.RoleId == null).Select(l => l.PublishedJson).FirstOrDefaultAsync(ct);
        return MenuLayoutRules.Deserialize(json) ?? MenuCatalog.DefaultLayout;
    }
}

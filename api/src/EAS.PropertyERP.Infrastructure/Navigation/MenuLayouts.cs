using EAS.PropertyERP.Core.Navigation;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Infrastructure.Navigation;

/// <summary>Which published sidebar a user gets (ERP module 02b): their role's own, else the company's, else the code default.</summary>
public static class MenuLayouts
{
    /// <summary>
    /// The layout for one member of the request's tenant. With several roles that have their own sidebar, the role first by
    /// name wins (the user's "Sidebar from" setting picks one explicitly, step 4).
    /// </summary>
    public static async Task<MenuLayout> ForUserAsync(AppDbContext db, Guid userId, CancellationToken ct)
    {
        var rows = await (
                from l in db.MenuLayouts.AsNoTracking()
                where l.PublishedJson != null
                      && (l.RoleId == null || db.UserRoles.Any(ur => ur.UserId == userId && ur.RoleId == l.RoleId))
                join r in db.Roles on l.RoleId equals r.Id into roles
                from r in roles.DefaultIfEmpty()
                select new { l.RoleId, l.PublishedJson, RoleName = r == null ? null : r.Name })
            .ToListAsync(ct);

        var chosen = rows.Where(x => x.RoleId != null).OrderBy(x => x.RoleName).FirstOrDefault()
                     ?? rows.FirstOrDefault(x => x.RoleId == null);
        return MenuLayoutRules.Deserialize(chosen?.PublishedJson) ?? MenuCatalog.DefaultLayout;
    }

    /// <summary>The company's published sidebar, or the code default: what a role without its own starts from.</summary>
    public static async Task<MenuLayout> CompanyAsync(AppDbContext db, CancellationToken ct)
    {
        var json = await db.MenuLayouts.AsNoTracking().Where(l => l.RoleId == null).Select(l => l.PublishedJson).FirstOrDefaultAsync(ct);
        return MenuLayoutRules.Deserialize(json) ?? MenuCatalog.DefaultLayout;
    }
}

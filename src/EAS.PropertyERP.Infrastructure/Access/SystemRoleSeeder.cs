using EAS.PropertyERP.Core.Access;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Infrastructure.Access;

/// <summary>
/// Seeds the system roles of ONE tenant (M03 §4): Owner (implicit all — no rows), Admin (all), Viewer (*.View).
/// Idempotent. The context must already run in that tenant's context (stamping + RLS).
/// </summary>
public static class SystemRoleSeeder
{
    private static readonly Dictionary<string, string> Descriptions = new()
    {
        [SystemRoles.Owner] = "Organization owner. Has every permission, including future ones.",
        [SystemRoles.Admin] = "Full access to all modules.",
        [SystemRoles.Viewer] = "Read-only access.",
    };

    public static async Task<IReadOnlyDictionary<string, Role>> EnsureAsync(AppDbContext db, DateTimeOffset now, CancellationToken ct)
    {
        var existing = await db.Roles.Where(r => r.IsSystem).ToDictionaryAsync(r => r.NormalizedName, ct);
        foreach (var name in SystemRoles.All)
        {
            var normalized = SystemRoles.Normalize(name);
            if (existing.ContainsKey(normalized)) continue;

            var role = new Role
            {
                Id = Uuid.New(), Name = name, NormalizedName = normalized, IsSystem = true,
                Description = Descriptions[name], CreatedAt = now,
            };
            db.Roles.Add(role);
            existing[normalized] = role;

            var defaults = name switch
            {
                SystemRoles.Admin => Permissions.AdminDefaults,
                SystemRoles.Viewer => Permissions.ViewerDefaults,
                _ => [],
            };
            foreach (var code in defaults)
                db.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionCode = code });
        }

        await db.SaveChangesAsync(ct);
        return SystemRoles.All.ToDictionary(n => n, n => existing[SystemRoles.Normalize(n)]);
    }
}

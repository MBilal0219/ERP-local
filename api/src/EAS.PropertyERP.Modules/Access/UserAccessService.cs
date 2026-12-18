using EAS.PropertyERP.Core.Access;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Navigation;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Access;

/// <param name="FromRoles">What the user's roles give (enabled modules only).</param>
/// <param name="Effective">What the user can do now: roles ∪ Grant − Deny.</param>
public sealed record UserAccess(
    Guid UserId, bool IsOwner, IReadOnlyList<string> FromRoles, IReadOnlyList<string> Grant, IReadOnlyList<string> Deny,
    IReadOnlyList<string> Effective);

/// <summary>
/// Per-user Grant / Deny on top of the roles (ERP module 02b), e.g. one cashier may post invoices and another may not.
/// The change reaches the user at once: the permission cache is cleared and the live hub tells their sessions to re-read /me.
/// </summary>
public sealed class UserAccessService(
    AppDbContext db, ITenantContext tenant, ITenantModules modules, IPermissionService permissions, IAuditLogger audit, IClock clock)
{
    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid ActorId => tenant.UserId ?? Guid.Empty;

    /// <summary>Module → page → permissions of the modules switched on.</summary>
    public async Task<IReadOnlyList<AccessModule>> CatalogAsync(CancellationToken ct = default)
    {
        var enabled = await modules.EnabledAsync(TenantId, ct);
        return AccessCatalog.Build(code => Permissions.IsAvailable(code, enabled));
    }

    public async Task<UserAccess> GetAsync(Guid userId, CancellationToken ct = default)
    {
        var membership = await MembershipAsync(userId, ct);
        var enabled = await modules.EnabledAsync(TenantId, ct);
        var fromRoles = await (
                from ur in db.UserRoles
                join rp in db.RolePermissions on new { ur.TenantId, ur.RoleId } equals new { rp.TenantId, rp.RoleId }
                where ur.UserId == userId
                select rp.PermissionCode)
            .Distinct()
            .ToListAsync(ct);
        var overrides = await db.UserPermissionOverrides.Where(o => o.UserId == userId).ToListAsync(ct);
        var effective = await permissions.GetAsync(TenantId, userId, ct);

        return new UserAccess(
            userId,
            membership.IsOwner,
            fromRoles.Where(c => Permissions.IsAvailable(c, enabled)).Order().ToList(),
            overrides.Where(o => o.Effect == PermissionEffect.Grant).Select(o => o.PermissionCode).Order().ToList(),
            overrides.Where(o => o.Effect == PermissionEffect.Deny).Select(o => o.PermissionCode).Order().ToList(),
            effective.Order().ToList());
    }

    /// <summary>Replaces the user's Grant and Deny lists. Codes of modules that are off are kept as they were.</summary>
    public async Task<UserAccess> SetAsync(Guid userId, IReadOnlyList<string> grant, IReadOnlyList<string> deny, CancellationToken ct = default)
    {
        var membership = await MembershipAsync(userId, ct);
        if (membership.IsOwner)
            throw ProblemException.BadRequest(AccessErrors.OwnerRolesLocked, "The owner always has every permission; their access cannot be changed.");

        var grantSet = grant.Distinct().ToHashSet();
        var denySet = deny.Distinct().ToHashSet();
        var unknown = grantSet.Concat(denySet).FirstOrDefault(c => !Permissions.Exists(c));
        if (unknown is not null) throw ProblemException.BadRequest(AccessErrors.PermissionUnknown, $"Unknown permission: {unknown}.");
        var both = grantSet.Intersect(denySet).FirstOrDefault();
        if (both is not null) throw ProblemException.BadRequest(AccessErrors.PermissionUnknown, $"A permission cannot be granted and denied at once: {both}.");

        var enabled = await modules.EnabledAsync(TenantId, ct);
        var existing = await db.UserPermissionOverrides.Where(o => o.UserId == userId).ToListAsync(ct);
        var off = grantSet.Concat(denySet)
            .Where(c => !Permissions.IsAvailable(c, enabled) && existing.All(o => o.PermissionCode != c))
            .FirstOrDefault();
        if (off is not null) throw ProblemException.BadRequest(AccessErrors.PermissionUnknown, $"This permission's module is not switched on: {off}.");

        var before = new
        {
            grant = existing.Where(o => o.Effect == PermissionEffect.Grant).Select(o => o.PermissionCode).Order().ToList(),
            deny = existing.Where(o => o.Effect == PermissionEffect.Deny).Select(o => o.PermissionCode).Order().ToList(),
        };

        var wanted = grantSet.Select(c => (c, PermissionEffect.Grant)).Concat(denySet.Select(c => (c, PermissionEffect.Deny)))
            .ToDictionary(x => x.c, x => x.Item2);
        foreach (var row in existing)
        {
            // A switched-off module's row stays as it was: it is not on the screen, so leaving it out does not mean "remove".
            if (!Permissions.IsAvailable(row.PermissionCode, enabled) && !wanted.ContainsKey(row.PermissionCode)) continue;
            if (!wanted.TryGetValue(row.PermissionCode, out var effect)) db.UserPermissionOverrides.Remove(row);
            else if (row.Effect != effect)
            {
                row.Effect = effect;
                row.SetBy = ActorId;
                row.SetAt = clock.UtcNow;
            }
        }
        foreach (var (code, effect) in wanted.Where(w => existing.All(o => o.PermissionCode != w.Key)))
            db.UserPermissionOverrides.Add(new UserPermissionOverride
            {
                UserId = userId, PermissionCode = code, Effect = effect, SetBy = ActorId, SetAt = clock.UtcNow,
            });
        await db.SaveChangesAsync(ct);
        permissions.InvalidateUser(TenantId, userId);

        var after = await GetAsync(userId, ct);
        if (!before.grant.SequenceEqual(after.Grant) || !before.deny.SequenceEqual(after.Deny))
            await audit.WriteAsync(new AuditEntry(AuditActions.UserAccessChanged, TenantId, ActorId, "User", userId,
                new { before, after = new { grant = after.Grant, deny = after.Deny } }), ct);
        return after;
    }

    private async Task<TenantMembership> MembershipAsync(Guid userId, CancellationToken ct) =>
        await db.TenantMemberships.FirstOrDefaultAsync(m => m.TenantId == TenantId && m.UserId == userId, ct)
        ?? throw ProblemException.NotFound(AccessErrors.UserNotFound, "User not found.");
}

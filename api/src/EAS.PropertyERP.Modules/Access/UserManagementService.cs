using EAS.PropertyERP.Core.Access;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Identity;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Company.Branches;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Access;

/// <summary>Users of the CURRENT tenant (M03 §6). Every query is scoped by ITenantContext; cross-tenant ids → 404.</summary>
public sealed class UserManagementService(
    AppDbContext db,
    ITenantContext tenant,
    InviteService invites,
    UserRoleAssigner roles,
    UserBranchService branches,
    SessionService sessions,
    AuthStateCache authState,
    IPermissionService permissions,
    IAuditLogger audit,
    IClock clock)
{
    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid ActorId => tenant.UserId ?? Guid.Empty;

    public async Task<PagedResult<UserListItem>> ListAsync(string? search, PageRequest page, CancellationToken ct = default)
    {
        var tenantId = TenantId;
        var query =
            from m in db.TenantMemberships
            join u in db.Users on m.UserId equals u.Id
            where m.TenantId == tenantId
            select new { m, u };
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(x => x.u.FullName.Contains(term) || x.u.Email!.Contains(term));
        }

        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(x => x.m.IsOwner).ThenBy(x => x.u.FullName)
            .Skip(page.Skip).Take(page.Size)
            .Select(x => new { x.u.Id, x.u.FullName, x.u.Email, x.m.IsOwner, x.m.IsActive, x.m.DeactivatedAt, x.u.LastLoginAt, x.m.JoinedAt })
            .ToListAsync(ct);

        var roleMap = await roles.RolesOfAsync(rows.Select(r => r.Id).ToList(), ct);
        var branchMap = await BranchNamesAsync(rows.Select(r => r.Id).ToList(), ct);
        var items = rows.Select(r => new UserListItem(r.Id, r.FullName, r.Email!, r.IsOwner, UserStatus.Of(r.IsActive, r.DeactivatedAt),
            roleMap.GetValueOrDefault(r.Id, []), branchMap.GetValueOrDefault(r.Id, []), r.LastLoginAt, r.JoinedAt)).ToList();
        return new PagedResult<UserListItem>(items, total, page.Number, page.Size);
    }

    public async Task<UserListItem> GetAsync(Guid userId, CancellationToken ct = default)
    {
        var membership = await MembershipAsync(userId, ct);
        var user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == userId, ct);
        var userRoles = (await roles.RolesOfAsync([userId], ct)).GetValueOrDefault(userId, []);
        var branchNames = (await BranchNamesAsync([userId], ct)).GetValueOrDefault(userId, []);
        return new UserListItem(user.Id, user.FullName, user.Email!, membership.IsOwner,
            UserStatus.Of(membership.IsActive, membership.DeactivatedAt), userRoles, branchNames, user.LastLoginAt, membership.JoinedAt);
    }

    public async Task<Guid> InviteAsync(InviteUserCommand command, CancellationToken ct = default)
    {
        var tenantId = TenantId;
        var email = command.Email.Trim();
        var alreadyMember = await (from m in db.TenantMemberships join u in db.Users on m.UserId equals u.Id
                                   where m.TenantId == tenantId && u.NormalizedEmail == email.ToUpperInvariant() select m.Id).AnyAsync(ct);
        if (!alreadyMember) await EnsureSeatAvailableAsync(ct);
        var roleIds = await roles.ValidateAssignableAsync(command.RoleIds, ct);

        var created = await invites.CreateAsync(tenantId, email, command.FullName, ActorId, ct: ct);
        await roles.ReplaceAsync(created.UserId, roleIds, ct);
        await branches.AssignNewMemberAsync(created.UserId, command.BranchIds, ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.UserInvited, tenantId, ActorId, "User", created.UserId,
            new { email, roles = await roles.NamesAsync(roleIds, ct) }), ct);
        return created.UserId;
    }

    /// <summary>D11: active at once with the given password; the user must change it at the first sign-in.</summary>
    public async Task<Guid> CreateWithPasswordAsync(CreateUserCommand command, CancellationToken ct = default)
    {
        await EnsureSeatAvailableAsync(ct);
        var roleIds = await roles.ValidateAssignableAsync(command.RoleIds, ct);
        Guid userId;
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            userId = await invites.CreateWithPasswordAsync(TenantId, command.Email.Trim(), command.FullName, command.Password, ct: ct);
            await roles.ReplaceAsync(userId, roleIds, ct);
            await branches.AssignNewMemberAsync(userId, command.BranchIds, ct);
            await audit.WriteAsync(new AuditEntry(AuditActions.PasswordSetByAdmin, TenantId, ActorId, "User", userId,
                new { email = command.Email.Trim(), roles = await roles.NamesAsync(roleIds, ct) }), ct);
            await tx.CommitAsync(ct);
        }
        return userId;
    }

    public async Task UpdateRolesAsync(Guid userId, IReadOnlyList<Guid> roleIds, CancellationToken ct = default)
    {
        var membership = await MembershipAsync(userId, ct);
        if (membership.IsOwner)
            throw ProblemException.BadRequest(AccessErrors.OwnerRolesLocked, "The owner already has every permission; roles cannot be changed.");
        var valid = await roles.ValidateAssignableAsync(roleIds, ct);

        var before = (await roles.RolesOfAsync([userId], ct)).GetValueOrDefault(userId, []).Select(r => r.Name).ToList();
        await roles.ReplaceAsync(userId, valid, ct);
        permissions.InvalidateUser(TenantId, userId);
        await audit.WriteAsync(new AuditEntry(AuditActions.UserRolesChanged, TenantId, ActorId, "User", userId,
            new { before, after = await roles.NamesAsync(valid, ct) }), ct);   // roles list shows user counts
    }

    public async Task DeactivateAsync(Guid userId, CancellationToken ct = default)
    {
        var membership = await MembershipAsync(userId, ct);
        if (membership.IsOwner) throw ProblemException.BadRequest(AccessErrors.CannotDeactivateOwner, "The owner cannot be deactivated.");
        if (userId == ActorId) throw ProblemException.BadRequest(AccessErrors.CannotDeactivateSelf, "You cannot deactivate yourself.");

        var before = UserStatus.Of(membership.IsActive, membership.DeactivatedAt);
        membership.IsActive = false;
        membership.DeactivatedAt = clock.UtcNow;
        await db.UserInvites.Where(i => i.TenantId == TenantId && i.UserId == userId && i.AcceptedAt == null && i.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.RevokedAt, clock.UtcNow), ct);
        await db.SaveChangesAsync(ct);

        authState.InvalidateMembership(TenantId, userId);
        permissions.InvalidateUser(TenantId, userId);
        await sessions.RevokeAllForUserInTenantAsync(userId, TenantId, "membership_deactivated", ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.UserDeactivated, TenantId, ActorId, "User", userId,
            new { before, after = UserStatus.Deactivated }), ct);
    }

    /// <summary>
    /// Removes the user from THIS tenant: membership, roles, plaza access and pending invites. The login itself stays
    /// (it may belong to other tenants) and audit rows keep pointing at it. The user can be invited again later.
    /// </summary>
    public async Task RemoveAsync(Guid userId, CancellationToken ct = default)
    {
        var membership = await MembershipAsync(userId, ct);
        if (membership.IsOwner) throw ProblemException.BadRequest(AccessErrors.CannotRemoveOwner, "The owner cannot be removed.");
        if (userId == ActorId) throw ProblemException.BadRequest(AccessErrors.CannotRemoveSelf, "You cannot remove yourself.");

        var email = await db.Users.Where(u => u.Id == userId).Select(u => u.Email!).FirstAsync(ct);
        var roleNames = (await roles.RolesOfAsync([userId], ct)).GetValueOrDefault(userId, []).Select(r => r.Name).ToList();
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            await db.UserRoles.Where(ur => ur.UserId == userId).ExecuteDeleteAsync(ct);
            await db.UserPermissionOverrides.Where(o => o.UserId == userId).ExecuteDeleteAsync(ct);
            await db.UserMenuSettings.Where(s => s.UserId == userId).ExecuteDeleteAsync(ct);
            await db.UserBranches.Where(x => x.UserId == userId).ExecuteDeleteAsync(ct);
            await db.UserPlazaAccess.Where(a => a.UserId == userId).ExecuteDeleteAsync(ct);
            await db.UserInvites.Where(i => i.TenantId == TenantId && i.UserId == userId && i.AcceptedAt == null && i.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.RevokedAt, clock.UtcNow), ct);
            db.TenantMemberships.Remove(membership);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }

        authState.InvalidateMembership(TenantId, userId);
        permissions.InvalidateUser(TenantId, userId);
        await sessions.RevokeAllForUserInTenantAsync(userId, TenantId, "membership_removed", ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.UserRemoved, TenantId, ActorId, "User", userId, new { email, roles = roleNames }), ct);
    }

    public async Task ReactivateAsync(Guid userId, CancellationToken ct = default)
    {
        var membership = await MembershipAsync(userId, ct);
        if (membership.DeactivatedAt is null) throw new ProblemException(409, AccessErrors.NotDeactivated, "This user is not deactivated.");
        await EnsureSeatAvailableAsync(ct);

        var user = await db.Users.FirstAsync(u => u.Id == userId, ct);
        membership.DeactivatedAt = null;
        membership.IsActive = user.PasswordHash is not null;   // never accepted → back to Invited with a fresh invite
        await db.SaveChangesAsync(ct);
        if (!membership.IsActive) await invites.CreateAsync(TenantId, user.Email!, null, ActorId, ct: ct);

        authState.InvalidateMembership(TenantId, userId);
        permissions.InvalidateUser(TenantId, userId);
        await audit.WriteAsync(new AuditEntry(AuditActions.UserReactivated, TenantId, ActorId, "User", userId,
            new { before = UserStatus.Deactivated, after = UserStatus.Of(membership.IsActive, null) }), ct);
    }

    public async Task ResendInviteAsync(Guid userId, CancellationToken ct = default)
    {
        var membership = await MembershipAsync(userId, ct);
        if (UserStatus.Of(membership.IsActive, membership.DeactivatedAt) != UserStatus.Invited)
            throw new ProblemException(409, AccessErrors.NotInvited, "Only invited users who have not joined yet can get a new invitation.");
        var email = await db.Users.Where(u => u.Id == userId).Select(u => u.Email!).FirstAsync(ct);
        await invites.CreateAsync(TenantId, email, null, ActorId, ct: ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.UserInviteResent, TenantId, ActorId, "User", userId), ct);
    }

    private async Task<Dictionary<Guid, IReadOnlyList<string>>> BranchNamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct)
    {
        var rows = await (
                from ub in db.UserBranches
                join b in db.Branches on new { ub.TenantId, ub.BranchId } equals new { b.TenantId, BranchId = b.Id }
                where userIds.Contains(ub.UserId)
                orderby ub.IsDefault descending, b.Name
                select new { ub.UserId, b.Name })
            .ToListAsync(ct);
        return rows.GroupBy(r => r.UserId).ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(r => r.Name).ToList());
    }

    private async Task<TenantMembership> MembershipAsync(Guid userId, CancellationToken ct) =>
        await db.TenantMemberships.FirstOrDefaultAsync(m => m.TenantId == TenantId && m.UserId == userId, ct)
        ?? throw ProblemException.NotFound(AccessErrors.UserNotFound, "User not found.");

    /// <summary>Tenant.MaxUsers counts active + invited members (deactivated members free their seat).</summary>
    private async Task EnsureSeatAvailableAsync(CancellationToken ct)
    {
        var max = await db.Tenants.Where(t => t.Id == TenantId).Select(t => t.MaxUsers).FirstAsync(ct);
        if (max is null) return;
        var used = await db.TenantMemberships.CountAsync(m => m.TenantId == TenantId && m.DeactivatedAt == null, ct);
        if (used >= max)
            throw new ProblemException(409, AccessErrors.MaxUsersReached, $"Your plan allows {max} users. Deactivate a user or contact EAS to raise the limit.");
    }
}

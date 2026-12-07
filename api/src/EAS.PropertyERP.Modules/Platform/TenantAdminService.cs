using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Identity;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Access;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Platform;

/// <summary>
/// M01 §6 — super-admin view of tenants. Counts only, never business records. This is the ONLY module allowed
/// to use IgnoreQueryFilters (platform sessions also pass the RLS predicate via IsPlatform).
/// </summary>
public sealed class TenantAdminService(
    AppDbContext db,
    ITenantContext context,
    InviteService invites,
    PasswordService passwords,
    AuthService auth,
    SessionService sessions,
    AuthStateCache authState,
    IPermissionService permissions,
    IAuditLogger audit,
    IClock clock)
{
    private Guid ActorId => context.UserId ?? Guid.Empty;

    public async Task<PagedResult<TenantListItem>> ListAsync(string? search, TenantStatus? status, Guid? organizationId, PageRequest page, CancellationToken ct = default)
    {
        var query = db.Tenants.AsNoTracking().Where(t => t.DeletedAt == null);
        if (organizationId is { } orgId) query = query.Where(t => t.OrganizationId == orgId);
        if (!string.IsNullOrWhiteSpace(search)) query = query.Where(t => t.Name.Contains(search.Trim()) || t.Code.Contains(search.Trim()));
        if (status is { } s) query = query.Where(t => t.Status == s);

        var total = await query.CountAsync(ct);
        var items = await query.OrderBy(t => t.Name).Skip(page.Skip).Take(page.Size)
            .Select(t => new TenantListItem(
                t.Id, t.Name, t.Code, t.OrganizationId,
                db.Organizations.Where(o => o.Id == t.OrganizationId).Select(o => o.Name).FirstOrDefault(), t.Status,
                (from m in db.TenantMemberships join u in db.Users on m.UserId equals u.Id
                 where m.TenantId == t.Id && m.IsOwner select u.Email).FirstOrDefault(),
                db.TenantMemberships.Count(m => m.TenantId == t.Id && m.IsActive),
                db.TenantMemberships.Count(m => m.TenantId == t.Id && !m.IsActive && m.DeactivatedAt == null),
                null, null, t.SupportExpiresOn, t.CreatedAt))
            .ToListAsync(ct);
        return new PagedResult<TenantListItem>(items, total, page.Number, page.Size);
    }

    public async Task<TenantDetails> GetAsync(Guid id, CancellationToken ct = default)
    {
        var t = await FindAsync(id, ct);
        var members = await db.TenantMemberships.Where(m => m.TenantId == id).ToListAsync(ct);
        var ownerMembership = members.FirstOrDefault(m => m.IsOwner);
        TenantOwner? owner = null;
        if (ownerMembership is not null)
        {
            var u = await db.Users.AsNoTracking().FirstAsync(x => x.Id == ownerMembership.UserId, ct);
            owner = new TenantOwner(u.Id, u.Email!, u.FullName, UserStatus.Of(ownerMembership.IsActive, ownerMembership.DeactivatedAt));
        }
        var roles = await db.Roles.IgnoreQueryFilters([AppDbContext.TenantFilter]).CountAsync(r => r.TenantId == id, ct);
        var organization = await db.Organizations.Where(o => o.Id == t.OrganizationId).Select(o => o.Name).FirstOrDefaultAsync(ct);

        return new TenantDetails(t.Id, t.Name, t.Code, t.OrganizationId, organization, t.Status, t.SuspensionReason, t.MaxPlazas, t.MaxUnits, t.MaxUsers,
            t.SupportExpiresOn, t.PlanCode, t.CreatedAt, owner,
            members.Count(m => m.IsActive), members.Count(m => !m.IsActive && m.DeactivatedAt == null),
            members.Count(m => m.DeactivatedAt != null), roles, null, null, t.ReceivesNewModules);
    }

    public async Task UpdateAsync(Guid id, UpdateTenantCommand command, CancellationToken ct = default)
    {
        var t = await FindAsync(id, ct);
        if (t.OrganizationId != command.OrganizationId && !await db.Organizations.AnyAsync(o => o.Id == command.OrganizationId && o.DeletedAt == null, ct))
            throw ProblemException.BadRequest(PlatformErrors.OrganizationNotFound, "Choose an existing organization.");
        var before = new { t.OrganizationId, t.Name, t.MaxPlazas, t.MaxUnits, t.MaxUsers, t.SupportExpiresOn, t.PlanCode };
        t.OrganizationId = command.OrganizationId;
        t.Name = command.Name.Trim();
        (t.MaxPlazas, t.MaxUnits, t.MaxUsers) = (command.Limits.MaxPlazas, command.Limits.MaxUnits, command.Limits.MaxUsers);
        (t.SupportExpiresOn, t.PlanCode) = (command.Limits.SupportExpiresOn, command.Limits.PlanCode?.Trim());
        await db.SaveChangesAsync(ct);
        authState.InvalidateTenant(id);   // tenant name is part of the cached membership state
        await Audit(AuditActions.TenantUpdated, id, new { before, after = new { t.OrganizationId, t.Name, t.MaxPlazas, t.MaxUnits, t.MaxUsers, t.SupportExpiresOn, t.PlanCode } }, ct);
    }

    /// <summary>Takes effect on the next request of every session of the tenant (cache invalidation, M01 §8.7).</summary>
    public async Task SuspendAsync(Guid id, string reason, CancellationToken ct = default)
    {
        var t = await FindAsync(id, ct);
        if (t.Status == TenantStatus.Suspended) throw new ProblemException(409, PlatformErrors.AlreadySuspended, "Tenant is already suspended.");
        t.Status = TenantStatus.Suspended;
        t.SuspensionReason = reason.Trim();
        await db.SaveChangesAsync(ct);
        authState.InvalidateTenant(id);
        permissions.InvalidateTenant(id);
        await Audit(AuditActions.TenantSuspended, id, new { reason = t.SuspensionReason }, ct);
    }

    public async Task ReactivateAsync(Guid id, CancellationToken ct = default)
    {
        var t = await FindAsync(id, ct);
        if (t.Status != TenantStatus.Suspended) throw new ProblemException(409, PlatformErrors.NotSuspended, "Tenant is not suspended.");
        t.Status = TenantStatus.Active;
        t.SuspensionReason = null;
        await db.SaveChangesAsync(ct);
        authState.InvalidateTenant(id);
        await Audit(AuditActions.TenantReactivated, id, null, ct);
    }

    /// <summary>
    /// Soft delete: the tenant is closed (members are locked out on their next request, like a suspension that cannot
    /// be undone from the UI), disappears from platform lists and frees its code. Its data stays in the database.
    /// </summary>
    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var t = await FindAsync(id, ct);
        t.Status = TenantStatus.Closed;
        t.DeletedAt = clock.UtcNow;
        t.DeletedByUserId = ActorId;
        await db.UserInvites.Where(i => i.TenantId == id && i.AcceptedAt == null && i.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.RevokedAt, clock.UtcNow), ct);
        await db.SaveChangesAsync(ct);
        authState.InvalidateTenant(id);
        permissions.InvalidateTenant(id);
        await Audit(AuditActions.TenantDeleted, id, new { t.Name, t.Code }, ct);
    }

    public async Task ResendOwnerInviteAsync(Guid id, CancellationToken ct = default)
    {
        var (membership, owner) = await OwnerAsync(id, ct);
        if (membership.IsActive) throw new ProblemException(409, PlatformErrors.OwnerAlreadyActive, "The owner has already joined. Use reset access instead.");
        await invites.CreateAsync(id, owner.Email!, null, ActorId, asOwner: true, ct: ct);
        await Audit(AuditActions.OwnerInviteResent, id, new { owner.Email }, ct);
    }

    /// <summary>Signs the owner out everywhere (TokenVersion bump) and emails a password-reset link.</summary>
    public async Task ResetOwnerAccessAsync(Guid id, CancellationToken ct = default)
    {
        var (membership, owner) = await OwnerAsync(id, ct);
        if (!membership.IsActive || owner.PasswordHash is null)
            throw new ProblemException(409, PlatformErrors.OwnerNotActivated, "The owner has not joined yet. Resend the invitation instead.");
        await auth.BumpTokenVersionAsync(owner.Id, ct);
        await sessions.RevokeAllForUserAsync(owner.Id, "owner_access_reset", ct);
        await passwords.ForgotPasswordAsync(owner.Email!, ct);
        await Audit(AuditActions.OwnerAccessReset, id, new { owner.Email }, ct);
    }

    public async Task<PagedResult<PlatformAuditItem>> AuditAsync(Guid? tenantId, string? action, PageRequest page, CancellationToken ct = default)
    {
        var q = db.PlatformAuditLogs.AsNoTracking();
        if (tenantId is { } tid) q = q.Where(a => a.TenantId == tid);
        if (!string.IsNullOrWhiteSpace(action)) q = q.Where(a => a.Action.StartsWith(action.Trim()));
        var total = await q.CountAsync(ct);
        var items = await (
                from a in q.OrderByDescending(a => a.At).Skip(page.Skip).Take(page.Size)
                join t in db.Tenants on a.TenantId equals t.Id into ts from t in ts.DefaultIfEmpty()
                join u in db.Users on a.UserId equals u.Id into us from u in us.DefaultIfEmpty()
                select new PlatformAuditItem(a.Id, a.At, a.Action, a.TenantId, t != null ? t.Name : null, a.UserId,
                    u != null ? u.Email : null, a.EntityType, a.EntityId, a.Ip, a.ChangesJson))
            .ToListAsync(ct);
        return new PagedResult<PlatformAuditItem>(items, total, page.Number, page.Size);
    }

    private async Task<Tenant> FindAsync(Guid id, CancellationToken ct) =>
        await db.Tenants.FirstOrDefaultAsync(t => t.Id == id && t.DeletedAt == null, ct) ?? throw ProblemException.NotFound(PlatformErrors.TenantNotFound, "Tenant not found.");

    private async Task<(TenantMembership Membership, AppUser Owner)> OwnerAsync(Guid id, CancellationToken ct)
    {
        await FindAsync(id, ct);
        var membership = await db.TenantMemberships.FirstOrDefaultAsync(m => m.TenantId == id && m.IsOwner, ct)
            ?? throw ProblemException.NotFound(PlatformErrors.TenantNotFound, "Tenant has no owner.");
        return (membership, await db.Users.FirstAsync(u => u.Id == membership.UserId, ct));
    }

    // Platform actions go to PlatformAuditLog (TenantId recorded as the subject, not as a tenant context).
    private Task Audit(string action, Guid tenantId, object? changes, CancellationToken ct) =>
        audit.WriteAsync(new AuditEntry(action, null, ActorId, "Tenant", tenantId, changes, SubjectTenantId: tenantId), ct);
}

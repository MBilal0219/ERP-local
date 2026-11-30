using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Company.Branches;

/// <summary>Which branches each member of the current tenant may work in.</summary>
public sealed class UserBranchService(AppDbContext db, ITenantContext tenant, IPermissionService permissions, IAuditLogger audit)
{
    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();

    public async Task<UserBranches> GetAsync(Guid userId, CancellationToken ct = default)
    {
        await EnsureMemberAsync(userId, ct);
        var rows = await db.UserBranches.AsNoTracking().Where(x => x.UserId == userId).ToListAsync(ct);
        var all = await permissions.HasAsync(TenantId, userId, Permissions.Branches.ViewAll, ct);
        return new UserBranches(all, rows.Select(r => r.BranchId).ToList(), rows.FirstOrDefault(r => r.IsDefault)?.BranchId);
    }

    public async Task SetAsync(Guid userId, IReadOnlyList<Guid> branchIds, Guid? defaultBranchId, CancellationToken ct = default)
    {
        await EnsureMemberAsync(userId, ct);
        var ids = branchIds.Distinct().ToList();
        var found = await db.Branches.Where(b => ids.Contains(b.Id)).Select(b => new { b.Id, b.Name }).ToListAsync(ct);
        if (found.Count != ids.Count) throw ProblemException.BadRequest(CompanyErrors.BranchInvalid, "One or more branches do not exist.");
        if (defaultBranchId is { } d && !ids.Contains(d))
            throw ProblemException.BadRequest(CompanyErrors.BranchInvalid, "The default branch must be one of the assigned branches.");
        var chosen = defaultBranchId ?? (ids.Count > 0 ? ids[0] : null);

        var outer = db.Database.CurrentTransaction;   // creating a user already runs in a transaction
        await using (var tx = outer is null ? await db.Database.BeginTransactionAsync(ct) : null)
        {
            var rows = await db.UserBranches.Where(x => x.UserId == userId).ToListAsync(ct);
            db.UserBranches.RemoveRange(rows.Where(r => !ids.Contains(r.BranchId)));
            // The old default is cleared first: the "one default" index is checked per statement.
            foreach (var row in rows) row.IsDefault = false;
            await db.SaveChangesAsync(ct);
            foreach (var id in ids)
            {
                var row = rows.FirstOrDefault(r => r.BranchId == id);
                if (row is null) db.UserBranches.Add(new UserBranch { UserId = userId, BranchId = id, IsDefault = id == chosen });
                else row.IsDefault = id == chosen;
            }
            await db.SaveChangesAsync(ct);
            if (tx is not null) await tx.CommitAsync(ct);
        }

        await audit.WriteAsync(new AuditEntry(AuditActions.UserBranchesChanged, TenantId, tenant.UserId, "User", userId,
            new { branches = found.Select(f => f.Name).Order().ToList(), defaultBranch = found.FirstOrDefault(f => f.Id == chosen)?.Name }), ct);
    }

    /// <summary>New member without a chosen branch → head office.</summary>
    public async Task AssignNewMemberAsync(Guid userId, IReadOnlyList<Guid>? branchIds, CancellationToken ct = default)
    {
        if (branchIds is { Count: > 0 })
        {
            await SetAsync(userId, branchIds, null, ct);
            return;
        }
        if (await db.UserBranches.AnyAsync(x => x.UserId == userId, ct)) return;
        var headOffice = await db.Branches.Where(b => b.IsHeadOffice).Select(b => (Guid?)b.Id).FirstOrDefaultAsync(ct);
        if (headOffice is not { } id) return;
        db.UserBranches.Add(new UserBranch { UserId = userId, BranchId = id, IsDefault = true });
        await db.SaveChangesAsync(ct);
    }

    private async Task EnsureMemberAsync(Guid userId, CancellationToken ct)
    {
        if (!await db.TenantMemberships.AnyAsync(m => m.TenantId == TenantId && m.UserId == userId, ct))
            throw ProblemException.NotFound("user_not_found", "User not found.");
    }
}

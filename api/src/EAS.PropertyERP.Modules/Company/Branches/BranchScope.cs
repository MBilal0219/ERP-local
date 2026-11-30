using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Company.Branches;

/// <summary>Resolves the caller's branch access once per request. See <see cref="IBranchScope"/>.</summary>
public sealed class BranchScope(AppDbContext db, ITenantContext tenant, IPermissionService permissions, IHttpContextAccessor http) : IBranchScope
{
    /// <summary>The branch picked in the top bar. Absent = every branch the caller may see.</summary>
    public const string Header = "X-Branch-Id";

    private BranchAccess? resolved;

    public async Task<BranchAccess> GetAsync(CancellationToken ct = default)
    {
        if (resolved is not null) return resolved;
        var tenantId = tenant.TenantId ?? throw new TenantContextMissingException();
        var userId = tenant.UserId ?? Guid.Empty;

        var all = await permissions.HasAsync(tenantId, userId, Permissions.Branches.ViewAll, ct);
        var assigned = await db.UserBranches.AsNoTracking().Where(x => x.UserId == userId)
            .Select(x => new { x.BranchId, x.IsDefault }).ToListAsync(ct);
        var branches = await db.Branches.AsNoTracking().Select(b => new { b.Id, b.IsHeadOffice }).ToListAsync(ct);

        IReadOnlyList<Guid> allowed = all ? branches.Select(b => b.Id).ToList() : assigned.Select(a => a.BranchId).ToList();
        var defaultId = assigned.FirstOrDefault(a => a.IsDefault)?.BranchId
            ?? branches.FirstOrDefault(b => b.IsHeadOffice && allowed.Contains(b.Id))?.Id
            ?? (allowed.Count > 0 ? allowed[0] : null);
        var selected = RequestedBranch();
        if (selected is { } id && !allowed.Contains(id)) throw NotFound();

        return resolved = new BranchAccess(all, allowed, selected, defaultId);
    }

    public async Task<Guid> ResolveForWriteAsync(Guid? requested, CancellationToken ct = default)
    {
        var access = await GetAsync(ct);
        var branchId = requested ?? access.SelectedId ?? access.DefaultId
            ?? throw ProblemException.BadRequest(CompanyErrors.BranchRequired, "You are not assigned to a branch. Ask an administrator.");
        if (!access.Allows(branchId)) throw NotFound();
        if (!await db.Branches.AnyAsync(b => b.Id == branchId && b.IsActive, ct))
            throw ProblemException.BadRequest(CompanyErrors.BranchInactive, "This branch is closed. Choose another branch.");
        return branchId;
    }

    public async Task EnsureAllowedAsync(Guid branchId, CancellationToken ct = default)
    {
        if (!(await GetAsync(ct)).Allows(branchId)) throw NotFound();
    }

    private Guid? RequestedBranch() =>
        Guid.TryParse(http.HttpContext?.Request.Headers[Header].ToString(), out var id) ? id : null;

    private static ProblemException NotFound() => ProblemException.NotFound(CompanyErrors.BranchNotFound, "Branch not found.");
}

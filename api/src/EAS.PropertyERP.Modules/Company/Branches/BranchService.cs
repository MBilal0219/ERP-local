using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Company.Branches;

/// <summary>
/// Branches of the current tenant. The tenant creates as many as it needs. A branch with users or business rows is
/// closed (inactive), never deleted; the head office can be renamed but not closed.
/// </summary>
public sealed class BranchService(AppDbContext db, ITenantContext tenant, IAuditLogger audit, IClock clock)
{
    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid ActorId => tenant.UserId ?? Guid.Empty;

    public async Task<IReadOnlyList<BranchItem>> ListAsync(CancellationToken ct = default) =>
        await Project(db.Branches.OrderByDescending(b => b.IsHeadOffice).ThenBy(b => b.Name)).ToListAsync(ct);

    public async Task<BranchItem> GetAsync(Guid id, CancellationToken ct = default) =>
        await Project(db.Branches.Where(b => b.Id == id)).FirstOrDefaultAsync(ct) ?? throw NotFound();

    public async Task<Guid> CreateAsync(SaveBranchCommand command, CancellationToken ct = default)
    {
        var (code, name) = await ValidateAsync(command, null, ct);
        var branch = new Branch { Id = Uuid.New(), Code = code, Name = name, CreatedAt = clock.UtcNow, CreatedByUserId = ActorId };
        // Module 04: with the accounts module on, a new branch starts with Main cash (the chart seeder does the rest).
        branch.DefaultCashAccountId = await db.AccountNodes.Where(n => n.SystemKey == "CASH_MAIN").Select(n => (Guid?)n.Id).FirstOrDefaultAsync(ct);
        Apply(branch, command);
        db.Branches.Add(branch);
        await db.SaveChangesAsync(ct);
        // Module 07: while the company keeps stock, a new branch starts with the usual stores.
        if (await db.Stores.AnyAsync(s => s.BranchId != branch.Id, ct))
            await Stock.Stores.StoreService.EnsureDefaultsAsync(db, branch.Id, ActorId, clock.UtcNow, ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.BranchCreated, TenantId, ActorId, "Branch", branch.Id, Snapshot(branch)), ct);
        return branch.Id;
    }

    public async Task UpdateAsync(Guid id, SaveBranchCommand command, CancellationToken ct = default)
    {
        var branch = await db.Branches.FirstOrDefaultAsync(b => b.Id == id, ct) ?? throw NotFound();
        if (branch.IsHeadOffice && !command.IsActive)
            throw ProblemException.BadRequest(CompanyErrors.HeadOfficeLocked, "The head office cannot be closed.");
        var before = Snapshot(branch);
        (branch.Code, branch.Name) = await ValidateAsync(command, id, ct);
        Apply(branch, command);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.BranchUpdated, TenantId, ActorId, "Branch", id, new { before, after = Snapshot(branch) }), ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var branch = await db.Branches.FirstOrDefaultAsync(b => b.Id == id, ct) ?? throw NotFound();
        if (branch.IsHeadOffice) throw ProblemException.BadRequest(CompanyErrors.HeadOfficeLocked, "The head office cannot be deleted.");
        if (await db.UserBranches.AnyAsync(x => x.BranchId == id, ct)) throw InUse("users are assigned to it");

        db.Branches.Remove(branch);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 547 })
        {
            throw InUse("it already has records");   // any business table's composite FK
        }
        await audit.WriteAsync(new AuditEntry(AuditActions.BranchDeleted, TenantId, ActorId, "Branch", id, Snapshot(branch)), ct);
    }

    private IQueryable<BranchItem> Project(IQueryable<Branch> source) =>
        source.AsNoTracking().Select(b => new BranchItem(b.Id, b.Code, b.Name, b.Address, b.City, b.Phone, b.IsHeadOffice, b.IsActive,
            db.UserBranches.Count(x => x.BranchId == b.Id)));

    private async Task<(string Code, string Name)> ValidateAsync(SaveBranchCommand command, Guid? exceptId, CancellationToken ct)
    {
        var code = command.Code.Trim().ToUpperInvariant();
        var name = command.Name.Trim();
        if (await db.Branches.AnyAsync(b => b.Code == code && b.Id != exceptId, ct))
            throw new ProblemException(409, CompanyErrors.BranchCodeTaken, "Another branch already uses this code.");
        if (await db.Branches.AnyAsync(b => b.Name == name && b.Id != exceptId, ct))
            throw new ProblemException(409, CompanyErrors.BranchNameTaken, "Another branch already has this name.");
        return (code, name);
    }

    private static void Apply(Branch b, SaveBranchCommand c)
    {
        (b.Address, b.City, b.Phone) = (Clean(c.Address), Clean(c.City), Clean(c.Phone));
        b.IsActive = c.IsActive;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static object Snapshot(Branch b) => new { b.Code, b.Name, b.Address, b.City, b.Phone, b.IsActive };
    private static ProblemException NotFound() => ProblemException.NotFound(CompanyErrors.BranchNotFound, "Branch not found.");
    private static ProblemException InUse(string why) =>
        new(409, CompanyErrors.BranchInUse, $"This branch cannot be deleted because {why}. Close it instead.");
}

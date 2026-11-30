using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Infrastructure.Company;

/// <summary>
/// Every tenant has a head office from the start. Idempotent. The context must already run in that tenant's context.
/// </summary>
public static class BranchSeeder
{
    public static async Task<Branch> EnsureHeadOfficeAsync(AppDbContext db, Guid actorUserId, DateTimeOffset now, CancellationToken ct)
    {
        var headOffice = await db.Branches.FirstOrDefaultAsync(b => b.IsHeadOffice, ct);
        if (headOffice is not null) return headOffice;

        headOffice = new Branch
        {
            Id = Uuid.New(), Code = Branch.HeadOfficeCode, Name = Branch.HeadOfficeName, IsHeadOffice = true, IsActive = true,
            CreatedAt = now, CreatedByUserId = actorUserId,
        };
        db.Branches.Add(headOffice);
        await db.SaveChangesAsync(ct);
        return headOffice;
    }

    /// <summary>Ties the member to the head office when they have no branch yet.</summary>
    public static async Task EnsureAssignedAsync(AppDbContext db, Guid userId, Branch headOffice, CancellationToken ct)
    {
        if (await db.UserBranches.AnyAsync(x => x.UserId == userId, ct)) return;
        db.UserBranches.Add(new UserBranch { UserId = userId, BranchId = headOffice.Id, IsDefault = true });
        await db.SaveChangesAsync(ct);
    }
}

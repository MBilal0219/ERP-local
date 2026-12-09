using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts.Reports;
using EAS.PropertyERP.Modules.Company.Branches;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Accounts.CashBank;

/// <summary>
/// Module 04: cash boxes and bank accounts are ordinary sub accounts of type Cash / Bank (as in eas-accounts);
/// this lists them in one place with balances and keeps each branch's default cash account.
/// </summary>
public sealed class CashBankService(AppDbContext db, ITenantContext tenant, IBranchScope branches, BalanceReader balances, IAuditLogger audit)
{
    private static readonly AccountType[] Kinds = [AccountType.Cash, AccountType.Bank];
    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();

    public async Task<CashBankOverview> OverviewAsync(CancellationToken ct = default)
    {
        var access = await branches.GetAsync(ct);
        var nodes = await db.AccountNodes.AsNoTracking().Where(n => Kinds.Contains(n.Type)).OrderBy(n => n.Code).ToListAsync(ct);
        var parentIds = nodes.Where(n => n.IsPostable).Select(n => n.ParentId!.Value).ToHashSet();
        var parents = await db.AccountNodes.AsNoTracking().Where(n => parentIds.Contains(n.Id)).ToDictionaryAsync(n => n.Id, n => n.Name, ct);
        var own = await balances.ClosingAsync(null, access.VisibleIds, ct);
        var visible = await db.Branches.AsNoTracking().Where(b => b.IsActive && (access.All || access.AllowedIds.Contains(b.Id)))
            .OrderByDescending(b => b.IsHeadOffice).ThenBy(b => b.Name).ToListAsync(ct);

        var accounts = nodes.Where(n => n.IsPostable).Select(n => new CashBankAccount(
            n.Id, n.Code, n.Name, n.Type, n.ParentId!.Value, parents.GetValueOrDefault(n.ParentId!.Value, ""), own.GetValueOrDefault(n.Id), n.IsActive, n.IsFrozen,
            n.BankBranch, n.BankAccountNo, n.Iban, visible.Where(b => b.DefaultCashAccountId == n.Id).Select(b => b.Id).ToList())).ToList();
        var heads = nodes.Where(n => n.IsControl && n.IsActive).Select(n => new CashBankHead(n.Id, n.Code, n.Name, n.Type)).ToList();
        var branchCash = visible.Select(b => new BranchCash(b.Id, b.Name, b.IsHeadOffice, b.DefaultCashAccountId)).ToList();
        return new CashBankOverview(accounts, heads, branchCash);
    }

    /// <summary>Sets (or clears, with null) the cash account a branch's cash vouchers start with.</summary>
    public async Task SetDefaultCashAsync(Guid branchId, Guid? accountId, CancellationToken ct = default)
    {
        var access = await branches.GetAsync(ct);
        var branch = await db.Branches.FirstOrDefaultAsync(b => b.Id == branchId, ct);
        if (branch is null || !(access.All || access.AllowedIds.Contains(branchId)))
            throw ProblemException.NotFound(CompanyErrors.BranchNotFound, "Branch not found.");
        if (accountId is { } id && !await db.AccountNodes.AnyAsync(n => n.Id == id && n.IsPostable && n.Type == AccountType.Cash && n.IsActive, ct))
            throw ProblemException.BadRequest(AccountsErrors.AccountTypeInvalid, "Choose an active cash account.");

        var before = branch.DefaultCashAccountId;
        if (before == accountId) return;
        branch.DefaultCashAccountId = accountId;
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.BranchDefaultCashChanged, TenantId, tenant.UserId, "Branch", branchId,
            new { before, after = accountId }), ct);
    }
}

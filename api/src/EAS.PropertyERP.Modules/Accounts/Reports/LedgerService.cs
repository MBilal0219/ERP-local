using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Accounts.Reports;

/// <param name="Against">The other account(s) of the voucher.</param>
public sealed record LedgerRow(
    Guid EntryId, DateOnly Date, string VoucherNo, string VoucherType, string? Reference, string? Narration, string Against, string AccountName,
    Guid BranchId, decimal Debit, decimal Credit, decimal Balance, bool IsReversed);

public sealed record LedgerView(
    Guid AccountId, string Code, string Name, AccountNature Nature, bool IsGroup, string Path, Guid? PartyId,
    DateOnly From, DateOnly To, decimal Opening, decimal Debit, decimal Credit, decimal Closing, IReadOnlyList<LedgerRow> Rows, bool IsTruncated);

/// <summary>Ledger of one account, or of everything under a group, with a running balance (debit positive).</summary>
public sealed class LedgerService(AppDbContext db, IBranchScope branches)
{
    private const int MaxRows = 5000;

    public async Task<LedgerView> GetAsync(Guid accountId, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var nodes = await db.AccountNodes.AsNoTracking().ToListAsync(ct);
        var byId = nodes.ToDictionary(n => n.Id);
        if (!byId.TryGetValue(accountId, out var account)) throw NotFound();
        var access = await branches.GetAsync(ct);
        if (account.PartyId is { } partyId)
        {
            var partyBranch = await db.Parties.Where(p => p.Id == partyId).Select(p => p.BranchId).FirstOrDefaultAsync(ct);
            if (partyBranch is { } b && !access.Allows(b)) throw NotFound();   // a party of a branch the caller cannot see
        }

        var children = nodes.ToLookup(n => n.ParentId);
        var ids = new List<Guid>();
        void Collect(AccountNode n)
        {
            if (n.IsPostable) ids.Add(n.Id);
            foreach (var c in children[n.Id]) Collect(c);
        }
        Collect(account);

        var visible = access.VisibleIds;
        var lines = db.JournalLines.AsNoTracking().Where(l => ids.Contains(l.AccountId) && visible.Contains(l.BranchId));
        var opening = await lines.Where(l => l.EntryDate < from).SumAsync(l => l.Debit - l.Credit, ct);
        var inRange = lines.Where(l => l.EntryDate >= from && l.EntryDate <= to);
        var totals = await inRange.GroupBy(_ => 1).Select(g => new { Debit = g.Sum(l => l.Debit), Credit = g.Sum(l => l.Credit) }).FirstOrDefaultAsync(ct);
        var raw = await (
                from l in inRange
                join e in db.JournalEntries on new { l.TenantId, l.JournalEntryId } equals new { e.TenantId, JournalEntryId = e.Id }
                orderby l.EntryDate, e.CreatedAt, e.VoucherNo, l.LineNo
                select new
                {
                    l.AccountId, l.EntryDate, l.Debit, l.Credit, l.BranchId, LineNarration = l.Narration,
                    EntryId = e.Id, e.VoucherNo, e.VoucherType, e.Reference, e.Narration, e.Status,
                })
            .Take(MaxRows + 1).ToListAsync(ct);

        var entryIds = raw.Select(r => r.EntryId).Distinct().ToList();
        var others = (await db.JournalLines.AsNoTracking().Where(l => entryIds.Contains(l.JournalEntryId)).OrderBy(l => l.LineNo)
            .Select(l => new { l.JournalEntryId, l.AccountId, IsDebit = l.Debit > 0 }).ToListAsync(ct)).ToLookup(l => l.JournalEntryId);

        var balance = opening;
        var rows = raw.Take(MaxRows).Select(r =>
        {
            balance += r.Debit - r.Credit;
            var against = others[r.EntryId].Where(o => o.AccountId != r.AccountId && o.IsDebit != r.Debit > 0)
                .Select(o => byId[o.AccountId].Name).Distinct().ToList();
            return new LedgerRow(r.EntryId, r.EntryDate, r.VoucherNo, r.VoucherType, r.Reference, r.LineNarration ?? r.Narration,
                against.Count > 2 ? $"{against[0]}, {against[1]} +{against.Count - 2}" : string.Join(", ", against),
                byId[r.AccountId].Name, r.BranchId, r.Debit, r.Credit, balance, r.Status == JournalStatus.Reversed);
        }).ToList();

        var (debit, credit) = (totals?.Debit ?? 0, totals?.Credit ?? 0);
        return new LedgerView(account.Id, account.Code, account.Name, account.Nature, !account.IsPostable, Chart.ChartService.PathOf(account, byId), account.PartyId,
            from, to, opening, debit, credit, opening + debit - credit, rows, raw.Count > MaxRows);
    }

    private static ProblemException NotFound() => ProblemException.NotFound(AccountsErrors.AccountNotFound, "Account not found.");
}

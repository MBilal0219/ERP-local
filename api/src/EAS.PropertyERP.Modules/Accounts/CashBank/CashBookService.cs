using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Accounts.CashBank;

/// <param name="Against">The other account(s) of the voucher: who the money came from or went to.</param>
public sealed record BookLine(
    Guid EntryId, string VoucherNo, string VoucherType, Guid AccountId, string AccountName, string Against, string? Narration, string? Reference,
    decimal Receipt, decimal Payment, decimal Balance, bool IsReversed);

public sealed record BookDay(DateOnly Date, decimal Opening, decimal Receipts, decimal Payments, decimal Closing, IReadOnlyList<BookLine> Lines);

public sealed record BookAccount(Guid Id, string Code, string Name);

/// <summary>Cash book or bank book: every cash (or bank) account, or one, day by day (as eas-accounts' daily cash report).</summary>
public sealed record CashBook(
    AccountType Kind, Guid? AccountId, DateOnly From, DateOnly To, IReadOnlyList<BookAccount> Accounts,
    decimal Opening, decimal Receipts, decimal Payments, decimal Closing, IReadOnlyList<BookDay> Days, bool IsTruncated);

/// <summary>Module 04 part 4 — the daily cash book and bank book, read from the ledger lines like every report.</summary>
public sealed class CashBookService(AppDbContext db, IBranchScope branches)
{
    private const int MaxLines = 5000;

    public async Task<CashBook> GetAsync(AccountType kind, Guid? accountId, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        if (kind is not (AccountType.Cash or AccountType.Bank))
            throw ProblemException.BadRequest(AccountsErrors.AccountTypeInvalid, "Choose the cash book or the bank book.");
        if (to < from) throw ProblemException.BadRequest(AccountsErrors.VoucherInvalid, "The end date is before the start date.");

        var accounts = await db.AccountNodes.AsNoTracking().Where(a => a.Type == kind && a.IsPostable).OrderBy(a => a.Code)
            .Select(a => new BookAccount(a.Id, a.Code, a.Name)).ToListAsync(ct);
        if (accountId is { } one && accounts.All(a => a.Id != one))
            throw ProblemException.NotFound(AccountsErrors.AccountNotFound, $"Not a {kind.ToString().ToLowerInvariant()} account.");
        var ids = accountId is { } only ? [only] : accounts.Select(a => a.Id).ToList();
        var names = accounts.ToDictionary(a => a.Id, a => a.Name);

        var visible = (await branches.GetAsync(ct)).VisibleIds;
        var lines = db.JournalLines.AsNoTracking().Where(l => ids.Contains(l.AccountId) && visible.Contains(l.BranchId));
        var opening = await lines.Where(l => l.EntryDate < from).SumAsync(l => l.Debit - l.Credit, ct);
        var inRange = lines.Where(l => l.EntryDate >= from && l.EntryDate <= to);
        var raw = await (
                from l in inRange
                join e in db.JournalEntries on new { l.TenantId, l.JournalEntryId } equals new { e.TenantId, JournalEntryId = e.Id }
                orderby l.EntryDate, e.CreatedAt, e.VoucherNo, l.LineNo
                select new
                {
                    l.AccountId, l.EntryDate, l.Debit, l.Credit, LineNarration = l.Narration,
                    EntryId = e.Id, e.VoucherNo, e.VoucherType, e.Reference, e.Narration, e.Status,
                })
            .Take(MaxLines + 1).ToListAsync(ct);
        var shown = raw.Take(MaxLines).ToList();

        // The other side of each voucher, by name.
        var entryIds = shown.Select(r => r.EntryId).Distinct().ToList();
        var others = await db.JournalLines.AsNoTracking().Where(l => entryIds.Contains(l.JournalEntryId)).OrderBy(l => l.LineNo)
            .Select(l => new { l.JournalEntryId, l.AccountId, IsDebit = l.Debit > 0 }).ToListAsync(ct);
        var otherIds = others.Select(o => o.AccountId).Distinct().Where(id => !names.ContainsKey(id)).ToList();
        foreach (var n in await db.AccountNodes.AsNoTracking().Where(a => otherIds.Contains(a.Id)).Select(a => new { a.Id, a.Name }).ToListAsync(ct))
            names[n.Id] = n.Name;
        var byEntry = others.ToLookup(o => o.JournalEntryId);

        var balance = opening;
        var days = new List<BookDay>();
        foreach (var day in shown.GroupBy(r => r.EntryDate))
        {
            var dayOpening = balance;
            var bookLines = day.Select(r =>
            {
                balance += r.Debit - r.Credit;
                var against = byEntry[r.EntryId].Where(o => o.AccountId != r.AccountId && o.IsDebit != r.Debit > 0)
                    .Select(o => names[o.AccountId]).Distinct().ToList();
                return new BookLine(r.EntryId, r.VoucherNo, r.VoucherType, r.AccountId, names[r.AccountId],
                    against.Count > 2 ? $"{against[0]}, {against[1]} +{against.Count - 2}" : string.Join(", ", against),
                    r.LineNarration ?? r.Narration, r.Reference, r.Debit, r.Credit, balance, r.Status == JournalStatus.Reversed);
            }).ToList();
            days.Add(new BookDay(day.Key, dayOpening, bookLines.Sum(l => l.Receipt), bookLines.Sum(l => l.Payment), balance, bookLines));
        }

        var totals = await inRange.GroupBy(_ => 1).Select(g => new { Debit = g.Sum(l => l.Debit), Credit = g.Sum(l => l.Credit) }).FirstOrDefaultAsync(ct);
        var (receipts, payments) = (totals?.Debit ?? 0, totals?.Credit ?? 0);
        return new CashBook(kind, accountId, from, to, accounts, opening, receipts, payments, opening + receipts - payments, days, raw.Count > MaxLines);
    }
}

using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Purchasing;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using EAS.PropertyERP.Modules.Accounts;

namespace EAS.PropertyERP.Modules.Purchasing;

/// <summary>
/// What is owed to vendors, bill by bill (ERP module 08 step 4). There is no allocation table: like eas-accounts, a vendor's
/// account is one ledger. Every credit on it (a purchase, an opening balance, a journal) is a bill; every debit (a payment,
/// a return) pays bills off. A payment made with a purchase pays that purchase first; everything else pays the oldest bill
/// first. Reversed vouchers and their reversals cancel out and are left out. More debits than bills = an advance.
/// </summary>
public sealed class PayablesService(AppDbContext db, IBranchScope branches, IClock clock)
{
    private sealed record Movement(Guid EntryId, string VoucherNo, string VoucherType, DateOnly Date, DateTimeOffset CreatedAt, string? SourceType,
        Guid? SourceId, string? Reference, decimal Debit, decimal Credit);

    /// <summary>Open bills per vendor account, oldest first.</summary>
    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<PayableBill>>> OpenBillsAsync(
        IReadOnlyCollection<Guid> accountIds, DateOnly? asOf = null, CancellationToken ct = default)
    {
        var day = asOf ?? BusinessDate.Of(clock.UtcNow);
        var allowed = (await branches.GetAsync(ct)).AllowedIds;
        var rows = await (from l in db.JournalLines.AsNoTracking()
                          join e in db.JournalEntries on l.JournalEntryId equals e.Id
                          where accountIds.Contains(l.AccountId) && allowed.Contains(l.BranchId) && l.EntryDate <= day
                                && e.Status == JournalStatus.Posted && e.ReversalOfId == null
                          select new { l.AccountId, Move = new Movement(e.Id, e.VoucherNo, e.VoucherType, e.EntryDate, e.CreatedAt, e.SourceType, e.SourceId,
                              e.Reference, l.Debit, l.Credit) })
            .ToListAsync(ct);

        var purchaseIds = rows.Where(r => r.Move.SourceType == VoucherSources.Purchase && r.Move.SourceId is not null)
            .Select(r => r.Move.SourceId!.Value).Distinct().ToList();
        var dueDates = await db.Purchases.AsNoTracking().Where(p => purchaseIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.DueDate, ct);
        var creditDays = await db.Parties.AsNoTracking().Where(p => accountIds.Contains(p.LedgerAccountId))
            .ToDictionaryAsync(p => p.LedgerAccountId, p => p.CreditDays, ct);

        var result = new Dictionary<Guid, IReadOnlyList<PayableBill>>();
        foreach (var account in rows.GroupBy(r => r.AccountId))
        {
            var moves = account.Select(r => r.Move).OrderBy(m => m.Date).ThenBy(m => m.CreatedAt).ToList();
            var bills = moves.Where(m => m.Credit > 0).Select(m => new Open(m, m.Credit)).ToList();
            var payments = moves.Where(m => m.Debit > 0).ToList();

            // A payment posted with a purchase pays that purchase first.
            foreach (var pay in payments.Where(p => p.SourceType == VoucherSources.Purchase))
            {
                var left = pay.Debit;
                foreach (var bill in bills.Where(b => b.Move.SourceType == VoucherSources.Purchase && b.Move.SourceId == pay.SourceId && b.Left > 0))
                    left -= bill.Take(left);
                bills.Add(new Open(pay, 0) { Spare = left });   // what it did not use pays older bills below
            }
            var pool = payments.Where(p => p.SourceType != VoucherSources.Purchase).Sum(p => p.Debit) + bills.Sum(b => b.Spare);
            foreach (var bill in bills.Where(b => b.Left > 0))
            {
                if (pool <= 0) break;
                pool -= bill.Take(pool);
            }

            var days = creditDays.GetValueOrDefault(account.Key);
            result[account.Key] = bills.Where(b => b.Left > 0).Select(b =>
            {
                var m = b.Move;
                var due = m.SourceType == VoucherSources.Purchase && m.SourceId is { } pid && dueDates.GetValueOrDefault(pid) is { } d ? d
                    : days is > 0 ? m.Date.AddDays(days.Value) : m.Date;
                return new PayableBill(m.EntryId, m.VoucherNo, m.Date, due, m.SourceType == VoucherSources.Purchase ? m.SourceId : null, m.Reference,
                    m.Credit, b.Left, Math.Max(0, day.DayNumber - due.DayNumber));
            }).ToList();
        }
        return result;
    }

    /// <summary>Still owed on each posted purchase (0 when paid off).</summary>
    public async Task<IReadOnlyDictionary<Guid, decimal>> OutstandingByPurchaseAsync(IReadOnlyCollection<Guid> accountIds, CancellationToken ct = default)
    {
        var open = await OpenBillsAsync(accountIds, null, ct);
        return open.Values.SelectMany(b => b).Where(b => b.PurchaseId is not null)
            .GroupBy(b => b.PurchaseId!.Value).ToDictionary(g => g.Key, g => g.Sum(b => b.Outstanding));
    }

    /// <summary>Every vendor with a balance, split into not due / 1–30 / 31–60 / 61–90 / over 90 days late.</summary>
    public async Task<PayablesReport> AgeingAsync(DateOnly? asOf, string? search, CancellationToken ct = default)
    {
        var day = asOf ?? BusinessDate.Of(clock.UtcNow);
        var vendors = await db.Parties.AsNoTracking().Where(p => (p.Roles & PartyRoles.Vendor) != 0)
            .Select(p => new { p.Id, p.Code, p.Name, p.LedgerAccountId, p.CreditDays }).ToListAsync(ct);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            vendors = vendors.Where(v => v.Name.Contains(s, StringComparison.OrdinalIgnoreCase) || v.Code.Contains(s, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        var accountIds = vendors.Select(v => v.LedgerAccountId).ToList();
        var allowed = (await branches.GetAsync(ct)).AllowedIds;
        var balances = await db.JournalLines.AsNoTracking()
            .Where(l => accountIds.Contains(l.AccountId) && allowed.Contains(l.BranchId) && l.EntryDate <= day)
            .GroupBy(l => l.AccountId).Select(g => new { g.Key, Balance = g.Sum(l => l.Credit - l.Debit) })
            .ToDictionaryAsync(x => x.Key, x => x.Balance, ct);
        var open = await OpenBillsAsync(accountIds, day, ct);

        var rows = new List<PayablesRow>();
        foreach (var v in vendors)
        {
            var balance = balances.GetValueOrDefault(v.LedgerAccountId);
            if (balance == 0) continue;
            var bills = open.GetValueOrDefault(v.LedgerAccountId) ?? [];
            decimal Sum(Func<int, bool> when) => bills.Where(b => when(b.DaysOverdue)).Sum(b => b.Outstanding);
            rows.Add(new PayablesRow(v.Id, v.Code, v.Name, v.LedgerAccountId, v.CreditDays, balance,
                Sum(d => d == 0), Sum(d => d is >= 1 and <= 30), Sum(d => d is >= 31 and <= 60), Sum(d => d is >= 61 and <= 90), Sum(d => d > 90),
                bills.Count > 0 ? bills.Min(b => b.DueDate) : null));
        }
        rows = rows.OrderByDescending(r => r.Balance).ThenBy(r => r.Name).ToList();
        return new PayablesReport(day, rows, rows.Where(r => r.Balance > 0).Sum(r => r.Balance), -rows.Where(r => r.Balance < 0).Sum(r => r.Balance));
    }

    private sealed class Open(Movement move, decimal amount)
    {
        public Movement Move { get; } = move;
        public decimal Left { get; private set; } = amount;
        public decimal Spare { get; init; }

        public decimal Take(decimal available)
        {
            var take = Math.Min(Left, Math.Max(0, available));
            Left -= take;
            return take;
        }
    }
}

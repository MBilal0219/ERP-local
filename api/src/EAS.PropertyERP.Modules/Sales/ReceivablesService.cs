using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Sales;

/// <summary>
/// What customers still owe, bill by bill (ERP module 10 step 4) — the mirror of PayablesService. No allocation table: a
/// customer's account is one ledger. Every debit on it (an invoice, an opening balance, a journal) is a bill; every credit (a
/// receipt, a cheque, a return) pays bills off. Money received with an invoice pays that invoice first; everything else pays
/// the oldest bill first. Reversed vouchers and their reversals cancel out and are left out. More credits than bills = an advance.
/// </summary>
public sealed class ReceivablesService(AppDbContext db, IBranchScope branches, IClock clock)
{
    private sealed record Movement(Guid EntryId, string VoucherNo, DateOnly Date, DateTimeOffset CreatedAt, string? SourceType, Guid? SourceId,
        string? Reference, decimal Debit, decimal Credit);

    /// <summary>Open bills per customer account, oldest first.</summary>
    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<ReceivableBill>>> OpenBillsAsync(
        IReadOnlyCollection<Guid> accountIds, DateOnly? asOf = null, CancellationToken ct = default)
    {
        var day = asOf ?? BusinessDate.Of(clock.UtcNow);
        var allowed = (await branches.GetAsync(ct)).AllowedIds;
        var rows = await (from l in db.JournalLines.AsNoTracking()
                          join e in db.JournalEntries on l.JournalEntryId equals e.Id
                          where accountIds.Contains(l.AccountId) && allowed.Contains(l.BranchId) && l.EntryDate <= day
                                && e.Status == JournalStatus.Posted && e.ReversalOfId == null
                          select new { l.AccountId, Move = new Movement(e.Id, e.VoucherNo, e.EntryDate, e.CreatedAt, e.SourceType, e.SourceId, e.Reference,
                              l.Debit, l.Credit) })
            .ToListAsync(ct);

        var saleIds = rows.Where(r => r.Move.SourceType == VoucherSources.Sale && r.Move.SourceId is not null).Select(r => r.Move.SourceId!.Value).Distinct().ToList();
        var dueDates = await db.SaleInvoices.AsNoTracking().Where(s => saleIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.DueDate, ct);
        var creditDays = await db.Parties.AsNoTracking().Where(p => accountIds.Contains(p.LedgerAccountId))
            .ToDictionaryAsync(p => p.LedgerAccountId, p => p.CreditDays, ct);

        var result = new Dictionary<Guid, IReadOnlyList<ReceivableBill>>();
        foreach (var account in rows.GroupBy(r => r.AccountId))
        {
            var moves = account.Select(r => r.Move).OrderBy(m => m.Date).ThenBy(m => m.CreatedAt).ToList();
            var bills = moves.Where(m => m.Debit > 0).Select(m => new Open(m, m.Debit)).ToList();
            var receipts = moves.Where(m => m.Credit > 0).ToList();

            // Money received with an invoice pays that invoice first.
            foreach (var rec in receipts.Where(r => r.SourceType == VoucherSources.Sale))
            {
                var left = rec.Credit;
                foreach (var bill in bills.Where(b => b.Move.SourceType == VoucherSources.Sale && b.Move.SourceId == rec.SourceId && b.Left > 0))
                    left -= bill.Take(left);
                bills.Add(new Open(rec, 0) { Spare = left });   // what it did not use pays older bills below
            }
            var pool = receipts.Where(r => r.SourceType != VoucherSources.Sale).Sum(r => r.Credit) + bills.Sum(b => b.Spare);
            foreach (var bill in bills.Where(b => b.Left > 0))
            {
                if (pool <= 0) break;
                pool -= bill.Take(pool);
            }

            var days = creditDays.GetValueOrDefault(account.Key);
            result[account.Key] = bills.Where(b => b.Left > 0).Select(b =>
            {
                var m = b.Move;
                var due = m.SourceType == VoucherSources.Sale && m.SourceId is { } sid && dueDates.GetValueOrDefault(sid) is { } d ? d
                    : days is > 0 ? m.Date.AddDays(days.Value) : m.Date;
                return new ReceivableBill(m.EntryId, m.VoucherNo, m.Date, due, m.SourceType == VoucherSources.Sale ? m.SourceId : null, m.Reference,
                    m.Debit, b.Left, Math.Max(0, day.DayNumber - due.DayNumber));
            }).ToList();
        }
        return result;
    }

    /// <summary>Still to be received on each posted invoice (0 when paid off).</summary>
    public async Task<IReadOnlyDictionary<Guid, decimal>> OutstandingBySaleAsync(IReadOnlyCollection<Guid> accountIds, CancellationToken ct = default)
    {
        var open = await OpenBillsAsync(accountIds, null, ct);
        return open.Values.SelectMany(b => b).Where(b => b.SaleId is not null)
            .GroupBy(b => b.SaleId!.Value).ToDictionary(g => g.Key, g => g.Sum(b => b.Outstanding));
    }

    /// <summary>Every customer with a balance, split into not due / 1–30 / 31–60 / 61–90 / over 90 days late.</summary>
    public async Task<ReceivablesReport> AgeingAsync(DateOnly? asOf, string? search, CancellationToken ct = default)
    {
        var day = asOf ?? BusinessDate.Of(clock.UtcNow);
        var customers = await db.Parties.AsNoTracking().Where(p => (p.Roles & PartyRoles.Customer) != 0)
            .Select(p => new { p.Id, p.Code, p.Name, p.LedgerAccountId, p.CreditDays, p.CreditLimit }).ToListAsync(ct);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            customers = customers.Where(c => c.Name.Contains(s, StringComparison.OrdinalIgnoreCase) || c.Code.Contains(s, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        var accountIds = customers.Select(c => c.LedgerAccountId).ToList();
        var allowed = (await branches.GetAsync(ct)).AllowedIds;
        var balances = await db.JournalLines.AsNoTracking()
            .Where(l => accountIds.Contains(l.AccountId) && allowed.Contains(l.BranchId) && l.EntryDate <= day)
            .GroupBy(l => l.AccountId).Select(g => new { g.Key, Balance = g.Sum(l => l.Debit - l.Credit) })
            .ToDictionaryAsync(x => x.Key, x => x.Balance, ct);
        var open = await OpenBillsAsync(accountIds, day, ct);

        var rows = new List<ReceivablesRow>();
        foreach (var c in customers)
        {
            var balance = balances.GetValueOrDefault(c.LedgerAccountId);
            if (balance == 0) continue;
            var bills = open.GetValueOrDefault(c.LedgerAccountId) ?? [];
            decimal Sum(Func<int, bool> when) => bills.Where(b => when(b.DaysOverdue)).Sum(b => b.Outstanding);
            rows.Add(new ReceivablesRow(c.Id, c.Code, c.Name, c.LedgerAccountId, c.CreditDays, c.CreditLimit, balance,
                Sum(d => d == 0), Sum(d => d is >= 1 and <= 30), Sum(d => d is >= 31 and <= 60), Sum(d => d is >= 61 and <= 90), Sum(d => d > 90),
                bills.Count > 0 ? bills.Min(b => b.DueDate) : null));
        }
        rows = rows.OrderByDescending(r => r.Balance).ThenBy(r => r.Name).ToList();
        return new ReceivablesReport(day, rows, rows.Where(r => r.Balance > 0).Sum(r => r.Balance), -rows.Where(r => r.Balance < 0).Sum(r => r.Balance));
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

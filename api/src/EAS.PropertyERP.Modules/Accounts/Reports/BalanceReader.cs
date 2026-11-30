using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Accounts.Reports;

public readonly record struct Movement(decimal Opening, decimal Debit, decimal Credit)
{
    public decimal Closing => Opening + Debit - Credit;
    public static Movement operator +(Movement a, Movement b) => new(a.Opening + b.Opening, a.Debit + b.Debit, a.Credit + b.Credit);
}

/// <summary>Balances are never stored: every figure is summed from the ledger lines of the given branches. Debit positive.</summary>
public sealed class BalanceReader(AppDbContext db)
{
    /// <summary>Balance per account up to and including the date (null = everything).</summary>
    public async Task<Dictionary<Guid, decimal>> ClosingAsync(DateOnly? asOf, IReadOnlyList<Guid> branchIds, CancellationToken ct)
    {
        var lines = db.JournalLines.AsNoTracking().Where(l => branchIds.Contains(l.BranchId));
        if (asOf is { } date) lines = lines.Where(l => l.EntryDate <= date);
        return await lines.GroupBy(l => l.AccountId)
            .Select(g => new { g.Key, Balance = g.Sum(l => l.Debit - l.Credit) })
            .ToDictionaryAsync(x => x.Key, x => x.Balance, ct);
    }

    /// <summary>Opening (before from) and movement between the dates, per account.</summary>
    public async Task<Dictionary<Guid, Movement>> MovementAsync(DateOnly from, DateOnly to, IReadOnlyList<Guid> branchIds, CancellationToken ct)
    {
        var rows = await db.JournalLines.AsNoTracking()
            .Where(l => branchIds.Contains(l.BranchId) && l.EntryDate <= to)
            .GroupBy(l => l.AccountId)
            .Select(g => new
            {
                g.Key,
                Opening = g.Sum(l => l.EntryDate < from ? l.Debit - l.Credit : 0),
                Debit = g.Sum(l => l.EntryDate >= from ? l.Debit : 0),
                Credit = g.Sum(l => l.EntryDate >= from ? l.Credit : 0),
            })
            .ToListAsync(ct);
        return rows.ToDictionary(r => r.Key, r => new Movement(r.Opening, r.Debit, r.Credit));
    }

    public static Dictionary<Guid, decimal> RollUp(IEnumerable<AccountNode> nodes, IReadOnlyDictionary<Guid, decimal> own) =>
        RollUp(nodes, own, (a, b) => a + b);

    /// <summary>Adds every account's figure to all the groups above it.</summary>
    public static Dictionary<Guid, T> RollUp<T>(IEnumerable<AccountNode> nodes, IReadOnlyDictionary<Guid, T> own, Func<T, T, T> add) where T : struct
    {
        var byId = nodes.ToDictionary(n => n.Id);
        var totals = new Dictionary<Guid, T>();
        foreach (var (id, value) in own)
        {
            for (Guid? current = id; current is { } c && byId.TryGetValue(c, out var node); current = node.ParentId)
                totals[c] = totals.TryGetValue(c, out var sum) ? add(sum, value) : value;
        }
        return totals;
    }
}

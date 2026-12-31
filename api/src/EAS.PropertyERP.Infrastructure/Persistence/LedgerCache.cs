using System.Collections.Concurrent;
using EAS.PropertyERP.Core.Accounts;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Infrastructure.Persistence;

/// <summary>One posted, not-reversing journal line with its voucher header: what receivables and payables replay.</summary>
public sealed record LedgerMove(Guid AccountId, Guid BranchId, Guid EntryId, string VoucherNo, string VoucherType, DateOnly Date,
    DateTimeOffset CreatedAt, string? SourceType, Guid? SourceId, string? Reference, decimal Debit, decimal Credit);

/// <summary>
/// Party accounts' posted ledger lines kept in memory, so outstanding and ageing do not re-read the whole ledger on every
/// list. An account drops out of the cache once a write to it commits (<see cref="Interceptors.LiveChangesInterceptor"/>).
/// All branches and dates are kept; callers filter. Reads inside a transaction skip the cache: they may see rows that roll back.
/// shortcut: one process only (PM2 single instance) and memory grows with the party ledgers; move to Redis or a stored
/// balance before running two API processes. A hand-made DB edit to the journal needs an API restart.
/// </summary>
public sealed class LedgerCache
{
    private readonly ConcurrentDictionary<(Guid Tenant, Guid Account), IReadOnlyList<LedgerMove>> moves = new();
    private readonly ConcurrentDictionary<(Guid Tenant, Guid Account), long> versions = new();
    private readonly ConcurrentDictionary<Guid, long> tenantVersions = new();

    public async Task<IReadOnlyList<LedgerMove>> MovesAsync(AppDbContext db, Guid? tenantId, IReadOnlyCollection<Guid> accountIds, CancellationToken ct)
    {
        if (tenantId is not { } tenant || db.Database.CurrentTransaction is not null) return await LoadAsync(db, accountIds, ct);

        var result = new List<LedgerMove>();
        var missing = new List<Guid>();
        foreach (var account in accountIds.Distinct())
        {
            if (moves.TryGetValue((tenant, account), out var cached)) result.AddRange(cached);
            else missing.Add(account);
        }
        if (missing.Count == 0) return result;

        // Stamp before reading: a commit that lands while we read changes the stamp, and the stale answer is not kept.
        var stamp = Stamp(tenant, missing);
        var loaded = await LoadAsync(db, missing, ct);
        result.AddRange(loaded);
        if (Stamp(tenant, missing) == stamp)
        {
            var byAccount = loaded.ToLookup(m => m.AccountId);
            foreach (var account in missing) moves[(tenant, account)] = [.. byAccount[account]];
            if (Stamp(tenant, missing) != stamp) foreach (var account in missing) moves.TryRemove((tenant, account), out _);   // a commit slipped in
        }
        return result;
    }

    /// <summary>A write to these accounts committed.</summary>
    public void Changed(Guid tenant, IEnumerable<Guid> accounts)
    {
        foreach (var account in accounts)
        {
            versions.AddOrUpdate((tenant, account), 1, (_, v) => v + 1);
            moves.TryRemove((tenant, account), out _);
        }
    }

    /// <summary>A voucher header changed: which accounts it touches is not known here, so the tenant starts over.</summary>
    public void ChangedAll(Guid tenant)
    {
        tenantVersions.AddOrUpdate(tenant, 1, (_, v) => v + 1);
        foreach (var key in moves.Keys.Where(k => k.Tenant == tenant)) moves.TryRemove(key, out _);
    }

    private long Stamp(Guid tenant, List<Guid> accounts) =>
        tenantVersions.GetValueOrDefault(tenant) + accounts.Sum(a => versions.GetValueOrDefault((tenant, a)));

    private static Task<List<LedgerMove>> LoadAsync(AppDbContext db, IReadOnlyCollection<Guid> accountIds, CancellationToken ct) =>
        (from l in db.JournalLines.AsNoTracking()
         join e in db.JournalEntries on l.JournalEntryId equals e.Id
         where accountIds.Contains(l.AccountId) && e.Status == JournalStatus.Posted && e.ReversalOfId == null
         select new LedgerMove(l.AccountId, l.BranchId, e.Id, e.VoucherNo, e.VoucherType, l.EntryDate, e.CreatedAt, e.SourceType, e.SourceId,
             e.Reference, l.Debit, l.Credit))
        .ToListAsync(ct);
}

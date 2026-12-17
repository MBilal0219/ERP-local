using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts.Fiscal;
using EAS.PropertyERP.Modules.Company.Series;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Accounts.Posting;

/// <summary>See <see cref="IPostingService"/>.</summary>
public sealed class PostingService(
    AppDbContext db, ITenantContext tenant, IBranchScope branches, FiscalService fiscal, SeriesService series, IAuditLogger audit, IClock clock) : IPostingService
{
    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid ActorId => tenant.UserId ?? Guid.Empty;

    public Task<Guid> PostAsync(PostVoucherCommand command, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var branchId = await branches.ResolveForWriteAsync(command.BranchId, ct);
        var lines = Normalize(command.Lines);
        foreach (var other in lines.Select(l => l.BranchId).OfType<Guid>().Where(b => b != branchId).Distinct())
            await branches.ResolveForWriteAsync(other, ct);
        var accounts = await LoadAccountsAsync(lines.Select(l => l.AccountId), requireActive: true, ct);
        var entry = await AddEntryAsync(command.VoucherType, branchId, command.Date, command.Narration, command.Reference, command.SourceType, command.SourceId, lines, accounts, ct);
        await SaveEntryAsync(entry, ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.VoucherPosted, TenantId, ActorId, "JournalEntry", entry.Id,
            new { entry.VoucherNo, entry.EntryDate, entry.Amount, entry.SourceType }), ct);
        return entry.Id;
    }, ct);

    public Task<Guid> ReverseAsync(Guid entryId, DateOnly date, string reason, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        await AccountsLock.AcquireAsync(db, TenantId, $"voucher:{entryId:N}", ct);   // two people reversing the same voucher
        var original = await db.JournalEntries.Include(e => e.Lines).FirstOrDefaultAsync(e => e.Id == entryId, ct) ?? throw NotFound();
        await db.Entry(original).ReloadAsync(ct);
        if (!(await branches.GetAsync(ct)).Allows(original.BranchId)) throw NotFound();
        if (original.ReversalOfId is not null) throw new ProblemException(409, AccountsErrors.VoucherIsReversal, "A reversing voucher cannot be reversed.");
        if (original.Status == JournalStatus.Reversed) throw new ProblemException(409, AccountsErrors.VoucherAlreadyReversed, "This voucher is already reversed.");
        if (date < original.EntryDate) throw ProblemException.BadRequest(AccountsErrors.VoucherInvalid, "The reversal cannot be dated before the voucher.");

        var lines = original.Lines.OrderBy(l => l.LineNo).Select(l => new PostLine(l.AccountId, l.Credit, l.Debit, l.Narration, l.BranchId)).ToList();
        // An account deactivated since then must not block the correction.
        var accounts = await LoadAccountsAsync(lines.Select(l => l.AccountId), requireActive: false, ct);
        var reversal = await AddEntryAsync(original.VoucherType, original.BranchId, date, $"Reversal of {original.VoucherNo}: {reason.Trim()}",
            original.Reference, original.SourceType, original.SourceId, lines, accounts, ct);
        reversal.ReversalOfId = original.Id;
        reversal.ReversalReason = reason.Trim();
        await SaveEntryAsync(reversal, ct);
        original.Status = JournalStatus.Reversed;
        original.ReversedById = reversal.Id;
        original.ReversalReason = reason.Trim();
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.VoucherReversed, TenantId, ActorId, "JournalEntry", original.Id,
            new { original.VoucherNo, reversal = reversal.VoucherNo, reason }), ct);
        return reversal.Id;
    }, ct);

    private async Task<JournalEntry> AddEntryAsync(
        string type, Guid branchId, DateOnly date, string? narration, string? reference, string? sourceType, Guid? sourceId,
        IReadOnlyList<PostLine> lines, IReadOnlyDictionary<Guid, AccountNode> accounts, CancellationToken ct)
    {
        var year = await fiscal.EnsureOpenAsync(date, ct);
        var number = await series.NextAsync(type, branchId, date, ct);
        var entry = new JournalEntry
        {
            Id = Uuid.New(), BranchId = branchId, FiscalYearId = year.Id, VoucherType = type, Number = number.Number,
            VoucherNo = number.Text, EntryDate = date,
            Narration = Clean(narration), Reference = Clean(reference), SourceType = sourceType, SourceId = sourceId,
            Amount = lines.Sum(l => l.Debit), CreatedAt = clock.UtcNow, CreatedByUserId = ActorId,
        };
        var no = 0;
        foreach (var l in lines)
            entry.Lines.Add(new JournalLine
            {
                Id = Uuid.New(), LineNo = ++no, BranchId = l.BranchId ?? branchId, EntryDate = date, AccountId = l.AccountId, PartyId = accounts[l.AccountId].PartyId,
                Debit = l.Debit, Credit = l.Credit, Narration = Clean(l.Narration),
            });
        db.JournalEntries.Add(entry);
        return entry;
    }

    private static List<PostLine> Normalize(IReadOnlyList<PostLine> source)
    {
        var lines = source.Select(l => l with { Debit = Money(l.Debit), Credit = Money(l.Credit) }).ToList();
        if (lines.Count < 2) throw ProblemException.BadRequest(AccountsErrors.VoucherInvalid, "A voucher needs at least two lines.");
        if (lines.Any(l => l.Debit < 0 || l.Credit < 0 || (l.Debit > 0) == (l.Credit > 0)))
            throw ProblemException.BadRequest(AccountsErrors.VoucherInvalid, "Each line needs either a debit or a credit amount.");
        var (debit, credit) = (lines.Sum(l => l.Debit), lines.Sum(l => l.Credit));
        if (debit != credit)
            throw ProblemException.BadRequest(AccountsErrors.VoucherUnbalanced, $"Debit {debit:N2} and credit {credit:N2} are not equal.");
        return lines;
    }

    private async Task<IReadOnlyDictionary<Guid, AccountNode>> LoadAccountsAsync(IEnumerable<Guid> ids, bool requireActive, CancellationToken ct)
    {
        var distinct = ids.Distinct().ToList();
        var found = await db.AccountNodes.AsNoTracking().Where(a => distinct.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
        if (found.Count != distinct.Count) throw ProblemException.BadRequest(AccountsErrors.AccountNotFound, "One or more accounts do not exist.");
        var bad = found.Values.FirstOrDefault(a => !a.IsPostable || (requireActive && (!a.IsActive || a.IsFrozen)));
        if (bad is not null)
            throw ProblemException.BadRequest(AccountsErrors.AccountNotPostable,
                !bad.IsPostable ? $"\"{bad.Name}\" is a group. Choose an account under it." : $"\"{bad.Name}\" is {(bad.IsFrozen ? "frozen" : "inactive")}.");
        return found;
    }

    /// <summary>A series edited onto a pattern that was used before can hand out a number that already exists.</summary>
    private async Task SaveEntryAsync(JournalEntry entry, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 } sql && sql.Message.Contains("VoucherNo"))
        {
            throw new ProblemException(409, AccountsErrors.VoucherNumberTaken,
                $"Voucher number {entry.VoucherNo} is already used. Check the {entry.VoucherType} series in Settings → Series setup.");
        }
    }

    private static decimal Money(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static ProblemException NotFound() => ProblemException.NotFound(AccountsErrors.VoucherNotFound, "Voucher not found.");
}

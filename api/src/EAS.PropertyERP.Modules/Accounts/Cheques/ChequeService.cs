using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts.Mappings;
using EAS.PropertyERP.Modules.Accounts.Posting;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Accounts.Cheques;

/// <summary>
/// Module 04 — the cheque register. A cheque received posts Dr Cheques in hand / Cr party; a cheque issued posts
/// Dr party / Cr Issued cheques (the bank moves only when it clears). Each step is its own voucher and timeline event.
/// </summary>
public sealed partial class ChequeService(
    AppDbContext db, ITenantContext tenant, IBranchScope branches, IPostingService posting, AccountMappingService mappings,
    IAuditLogger audit, IClock clock)
{
    /// <summary>Cash, bank and cheque accounts are never the other side of a cheque.</summary>
    private static readonly AccountType[] NotParty = [AccountType.Cash, AccountType.Bank, AccountType.ChequesInHand, AccountType.IssuedCheques];
    /// <summary>"Due" on the register = cheque date within this many days.</summary>
    public const int DueWindowDays = 7;

    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid ActorId => tenant.UserId ?? Guid.Empty;

    public Task<Guid> ReceiveAsync(ReceiveChequeCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var (no, bank) = (Required(c.ChequeNo, "Enter the cheque number."), Required(c.BankName, "Enter the bank the cheque is drawn on."));
        Check(c.Amount, c.ChequeDate, c.EntryDate);
        var party = await PartyAccountAsync(c.AccountId, ct);
        var branchId = await branches.ResolveForWriteAsync(c.BranchId, ct);
        await AccountsLock.AcquireAsync(db, TenantId, "cheques", ct);
        if (await db.Cheques.AnyAsync(x => x.Direction == ChequeDirection.Received && x.ChequeNo == no && x.BankName == bank
                                           && x.AccountId == party.Id && x.Status != ChequeStatus.Cancelled, ct))
            throw Duplicate($"Cheque {no} of {bank} from {party.Name} is already recorded.");

        var inHand = await mappings.ResolveAsync(AccountMappingKeys.ChequesInHand, ct);
        var cheque = NewCheque(ChequeDirection.Received, ChequeStatus.InHand, branchId, no, bank, null, party, c.ChequeDate, c.EntryDate, c.Amount, c.Narration, c.Reference);
        var narration = cheque.Narration ?? $"Cheque {no} ({bank}) received from {party.Name}, dated {c.ChequeDate:dd MMM yyyy}";
        cheque.JournalEntryId = await posting.PostAsync(new PostVoucherCommand(VoucherTypes.ChequeReceived, branchId, c.EntryDate, narration,
            [PostLine.Dr(inHand.Id, c.Amount), PostLine.Cr(party.Id, c.Amount)], Reference(cheque), VoucherSources.Cheque, cheque.Id), ct);
        return await SaveNewAsync(cheque, AuditActions.ChequeReceived, ct);
    }, ct);

    public Task<Guid> IssueAsync(IssueChequeCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var no = Required(c.ChequeNo, "Enter the cheque number.");
        Check(c.Amount, c.ChequeDate, c.EntryDate);
        var party = await PartyAccountAsync(c.AccountId, ct);
        var bank = await db.AccountNodes.AsNoTracking().FirstOrDefaultAsync(a => a.Id == c.BankAccountId, ct);
        if (bank is null || bank.Type != AccountType.Bank || !bank.IsPostable || !bank.IsActive || bank.IsFrozen)
            throw ProblemException.BadRequest(AccountsErrors.ChequeInvalid, "Choose an active bank account the cheque is drawn on.");
        var branchId = await branches.ResolveForWriteAsync(c.BranchId, ct);
        await AccountsLock.AcquireAsync(db, TenantId, "cheques", ct);
        if (await db.Cheques.AnyAsync(x => x.Direction == ChequeDirection.Issued && x.ChequeNo == no && x.BankAccountId == bank.Id
                                           && x.Status != ChequeStatus.Cancelled, ct))
            throw Duplicate($"Cheque {no} of {bank.Name} is already issued.");

        var issued = await mappings.ResolveAsync(AccountMappingKeys.IssuedCheques, ct);
        var cheque = NewCheque(ChequeDirection.Issued, ChequeStatus.Issued, branchId, no, bank.Name, bank.Id, party, c.ChequeDate, c.EntryDate, c.Amount, c.Narration, c.Reference);
        var narration = cheque.Narration ?? $"Cheque {no} ({bank.Name}) issued to {party.Name}, dated {c.ChequeDate:dd MMM yyyy}";
        cheque.JournalEntryId = await posting.PostAsync(new PostVoucherCommand(VoucherTypes.ChequeIssued, branchId, c.EntryDate, narration,
            [PostLine.Dr(party.Id, c.Amount), PostLine.Cr(issued.Id, c.Amount)], Reference(cheque), VoucherSources.Cheque, cheque.Id), ct);
        return await SaveNewAsync(cheque, AuditActions.ChequeIssued, ct);
    }, ct);

    public async Task<ChequeRegister> ListAsync(ChequeFilter filter, CancellationToken ct = default)
    {
        var page = new PageRequest(filter.Page, filter.PageSize);
        var visible = (await branches.GetAsync(ct)).VisibleIds;
        var all = db.Cheques.AsNoTracking().Where(x => visible.Contains(x.BranchId));

        var query = all;
        if (filter.Direction is { } direction) query = query.Where(x => x.Direction == direction);
        if (filter.Status is { } status) query = query.Where(x => x.Status == status);
        if (filter.Pending) query = query.Where(x => Cheque.Pending.Contains(x.Status));
        if (filter.DueFrom is { } from) query = query.Where(x => x.ChequeDate >= from);
        if (filter.DueTo is { } to) query = query.Where(x => x.ChequeDate <= to);
        if (filter.AccountId is { } accountId) query = query.Where(x => x.AccountId == accountId || x.BankAccountId == accountId);
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.Trim();
            query = query.Where(x => x.ChequeNo.Contains(term) || x.BankName.Contains(term) || x.Narration!.Contains(term)
                                     || db.AccountNodes.Any(a => a.Id == x.AccountId && a.Name.Contains(term)));
        }

        var total = await query.CountAsync(ct);
        // Waiting cheques first, earliest date first; settled ones after, newest first.
        var items = await (
                from x in query
                    .OrderBy(x => Cheque.Pending.Contains(x.Status) ? 0 : 1)
                    .ThenBy(x => Cheque.Pending.Contains(x.Status) ? x.ChequeDate : DateOnly.MaxValue)
                    .ThenByDescending(x => x.ChequeDate).ThenByDescending(x => x.CreatedAt)
                    .Skip(page.Skip).Take(page.Size)
                join a in db.AccountNodes on new { x.TenantId, x.AccountId } equals new { a.TenantId, AccountId = a.Id }
                join b in db.Branches on new { x.TenantId, x.BranchId } equals new { b.TenantId, BranchId = b.Id }
                join e in db.JournalEntries on new { x.TenantId, x.JournalEntryId } equals new { e.TenantId, JournalEntryId = e.Id }
                join k in db.AccountNodes on x.BankAccountId equals k.Id into ks from k in ks.DefaultIfEmpty()
                select new { x, a, b, e, k })
            .ToListAsync(ct);
        var rows = items
            .OrderBy(r => Cheque.Pending.Contains(r.x.Status) ? 0 : 1)
            .ThenBy(r => Cheque.Pending.Contains(r.x.Status) ? r.x.ChequeDate : DateOnly.MaxValue)
            .ThenByDescending(r => r.x.ChequeDate).ThenByDescending(r => r.x.CreatedAt)
            .Select(r => new ChequeListItem(r.x.Id, r.x.Direction, r.x.Status, r.x.ChequeNo, r.x.BankName, r.x.ChequeDate, r.x.EntryDate, r.x.Amount,
                r.a.Id, r.a.Code, r.a.Name, r.x.BankAccountId, r.k?.Name, r.b.Id, r.b.Name, r.e.Id, r.e.VoucherNo))
            .ToList();

        return new ChequeRegister(new PagedResult<ChequeListItem>(rows, total, page.Number, page.Size), await SummaryAsync(all, ct));
    }

    /// <summary>Bounced cheques grouped by party, most first (module 04 report).</summary>
    public async Task<IReadOnlyList<BouncedByParty>> BouncedByPartyAsync(CancellationToken ct = default)
    {
        var visible = (await branches.GetAsync(ct)).VisibleIds;
        var rows = await (
                from x in db.Cheques.AsNoTracking().Where(x => x.Status == ChequeStatus.Bounced && visible.Contains(x.BranchId))
                join a in db.AccountNodes on new { x.TenantId, x.AccountId } equals new { a.TenantId, AccountId = a.Id }
                group new { x, a } by new { a.Id, a.Code, a.Name, x.Direction } into g
                select new
                {
                    g.Key.Id, g.Key.Code, g.Key.Name, g.Key.Direction, Count = g.Count(), Amount = g.Sum(r => r.x.Amount),
                    Last = g.SelectMany(r => r.x.Events).Where(e => e.Status == ChequeStatus.Bounced).Max(e => (DateOnly?)e.Date),
                })
            .ToListAsync(ct);
        return rows.OrderByDescending(r => r.Amount).ThenBy(r => r.Name)
            .Select(r => new BouncedByParty(r.Id, r.Code, r.Name, r.Direction, r.Count, r.Amount, r.Last ?? DateOnly.MinValue)).ToList();
    }

    public async Task<ChequeDetails> GetAsync(Guid id, CancellationToken ct = default)
    {
        var x = await db.Cheques.AsNoTracking().Include(c => c.Events).FirstOrDefaultAsync(c => c.Id == id, ct) ?? throw NotFound();
        if (!(await branches.GetAsync(ct)).Allows(x.BranchId)) throw NotFound();   // a cheque of another branch does not exist for this user

        var accountIds = new[] { x.AccountId, x.BankAccountId, x.EndorsedToAccountId }.OfType<Guid>().Distinct().ToList();
        var accounts = await db.AccountNodes.AsNoTracking().Where(a => accountIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
        var voucherIds = x.Events.Select(e => e.JournalEntryId).Append(x.JournalEntryId).OfType<Guid>().Distinct().ToList();
        var vouchers = await db.JournalEntries.AsNoTracking().Where(e => voucherIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.VoucherNo, ct);
        var userIds = x.Events.Select(e => e.CreatedByUserId).Append(x.CreatedByUserId).Distinct().ToList();
        var users = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        var branch = await db.Branches.Where(b => b.Id == x.BranchId).Select(b => b.Name).FirstAsync(ct);

        var events = x.Events.OrderBy(e => e.Date).ThenBy(e => e.CreatedAt)
            .Select(e => new ChequeEventItem(e.Id, e.Status, e.Date, e.Note, e.JournalEntryId,
                e.JournalEntryId is { } v ? vouchers.GetValueOrDefault(v) : null, users.GetValueOrDefault(e.CreatedByUserId), e.CreatedAt))
            .ToList();
        var party = accounts[x.AccountId];
        return new ChequeDetails(x.Id, x.Direction, x.Status, x.ChequeNo, x.BankName, x.ChequeDate, x.EntryDate, x.Amount,
            party.Id, party.Code, party.Name, x.PartyId, x.BankAccountId, x.BankAccountId is { } k ? accounts.GetValueOrDefault(k)?.Name : null,
            x.EndorsedToAccountId, x.EndorsedToAccountId is { } t ? accounts.GetValueOrDefault(t)?.Name : null, x.BranchId, branch,
            x.Narration, x.Reference, x.JournalEntryId, vouchers.GetValueOrDefault(x.JournalEntryId, ""),
            users.GetValueOrDefault(x.CreatedByUserId), x.CreatedAt, events, ChequeFlow.Allowed(x.Direction, x.Status));
    }

    private async Task<ChequeSummary> SummaryAsync(IQueryable<Cheque> all, CancellationToken ct)
    {
        var today = BusinessDate.Of(clock.UtcNow);
        var dueBy = today.AddDays(DueWindowDays);
        var groups = await all
            .Where(x => Cheque.Pending.Contains(x.Status) || x.Status == ChequeStatus.Bounced)
            .GroupBy(x => new { x.Direction, x.Status, Overdue = x.ChequeDate < today, Due = x.ChequeDate <= dueBy })
            .Select(g => new { g.Key.Direction, g.Key.Status, g.Key.Overdue, g.Key.Due, Count = g.Count(), Amount = g.Sum(x => x.Amount) })
            .ToListAsync(ct);

        var received = groups.Where(g => g.Direction == ChequeDirection.Received && g.Status is ChequeStatus.InHand or ChequeStatus.Deposited).ToList();
        var due = received.Where(g => g.Due && !g.Overdue).ToList();
        var overdue = received.Where(g => g.Overdue).ToList();
        var issued = groups.Where(g => g.Status == ChequeStatus.Issued).ToList();
        var bounced = groups.Where(g => g.Status == ChequeStatus.Bounced).ToList();
        return new ChequeSummary(
            received.Sum(g => g.Count), received.Sum(g => g.Amount), due.Sum(g => g.Count), due.Sum(g => g.Amount),
            overdue.Sum(g => g.Count), overdue.Sum(g => g.Amount), issued.Sum(g => g.Count), issued.Sum(g => g.Amount),
            bounced.Sum(g => g.Count), bounced.Sum(g => g.Amount));
    }

    private Cheque NewCheque(
        ChequeDirection direction, ChequeStatus status, Guid branchId, string no, string bankName, Guid? bankAccountId, AccountNode party,
        DateOnly chequeDate, DateOnly entryDate, decimal amount, string? narration, string? reference) => new()
    {
        Id = Uuid.New(), BranchId = branchId, Direction = direction, Status = status, ChequeNo = no, BankName = bankName,
        BankAccountId = bankAccountId, AccountId = party.Id, PartyId = party.PartyId, ChequeDate = chequeDate, EntryDate = entryDate,
        Amount = Math.Round(amount, 2, MidpointRounding.AwayFromZero), Narration = Clean(narration), Reference = Clean(reference),
        CreatedAt = clock.UtcNow, CreatedByUserId = ActorId,
    };

    private async Task<Guid> SaveNewAsync(Cheque cheque, string action, CancellationToken ct)
    {
        cheque.Events.Add(new ChequeEvent
        {
            Id = Uuid.New(), Status = cheque.Status, Date = cheque.EntryDate, JournalEntryId = cheque.JournalEntryId,
            Note = cheque.ChequeDate > cheque.EntryDate ? $"Post-dated to {cheque.ChequeDate:dd MMM yyyy}" : null,
            CreatedAt = clock.UtcNow, CreatedByUserId = ActorId,
        });
        db.Cheques.Add(cheque);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(action, TenantId, ActorId, "Cheque", cheque.Id,
            new { cheque.ChequeNo, cheque.BankName, cheque.Amount, cheque.ChequeDate, cheque.AccountId }), ct);
        return cheque.Id;
    }

    private async Task<AccountNode> PartyAccountAsync(Guid accountId, CancellationToken ct)
    {
        var account = await db.AccountNodes.AsNoTracking().FirstOrDefaultAsync(a => a.Id == accountId, ct)
                      ?? throw ProblemException.BadRequest(AccountsErrors.AccountNotFound, "Choose who the cheque is from or to.");
        if (NotParty.Contains(account.Type))
            throw ProblemException.BadRequest(AccountsErrors.ChequeInvalid, "A cheque's other side cannot be a cash, bank or cheques account.");
        return account;   // postable / active / frozen are checked by the posting service
    }

    private static void Check(decimal amount, DateOnly chequeDate, DateOnly entryDate)
    {
        if (amount <= 0 || amount > 9_999_999_999_999m) throw ProblemException.BadRequest(AccountsErrors.ChequeInvalid, "Enter the cheque amount.");
        if (chequeDate < entryDate.AddMonths(-6))
            throw ProblemException.BadRequest(AccountsErrors.ChequeInvalid, "This cheque is older than six months (stale).");
    }

    private static string Reference(Cheque c) => c.Reference ?? $"Chq {c.ChequeNo}";
    private static string Required(string? value, string message) =>
        string.IsNullOrWhiteSpace(value) ? throw ProblemException.BadRequest(AccountsErrors.ChequeInvalid, message) : value.Trim();
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static ProblemException Duplicate(string message) => new(409, AccountsErrors.ChequeDuplicate, message);
    private static ProblemException NotFound() => ProblemException.NotFound(AccountsErrors.ChequeNotFound, "Cheque not found.");
}

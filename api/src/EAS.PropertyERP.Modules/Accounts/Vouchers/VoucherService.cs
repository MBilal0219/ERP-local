using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts.Mappings;
using EAS.PropertyERP.Modules.Accounts.Posting;
using EAS.PropertyERP.Modules.Accounts.Reports;
using EAS.PropertyERP.Core.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Accounts.Vouchers;

/// <summary>Vouchers typed by users, and reading every voucher. All writing goes through <see cref="IPostingService"/>.</summary>
public sealed class VoucherService(
    AppDbContext db, IBranchScope branches, IPostingService posting, AccountMappingService mappings, ITenantContext tenant, BalanceReader balances)
{
    public async Task<PagedResult<VoucherListItem>> ListAsync(VoucherFilter filter, CancellationToken ct = default)
    {
        var page = new PageRequest(filter.Page, filter.PageSize);
        var visible = (await branches.GetAsync(ct)).VisibleIds;
        var query = db.JournalEntries.AsNoTracking().Where(e => visible.Contains(e.BranchId));
        if (!string.IsNullOrWhiteSpace(filter.Type)) query = query.Where(e => e.VoucherType == filter.Type);
        if (filter.From is { } from) query = query.Where(e => e.EntryDate >= from);
        if (filter.To is { } to) query = query.Where(e => e.EntryDate <= to);
        if (filter.PartyId is { } partyId) query = query.Where(e => e.Lines.Any(l => l.PartyId == partyId));
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.Trim();
            query = query.Where(e => e.VoucherNo.Contains(term) || e.Narration!.Contains(term) || e.Reference!.Contains(term));
        }

        var total = await query.CountAsync(ct);
        var items = await (
                from e in query.OrderByDescending(e => e.EntryDate).ThenByDescending(e => e.CreatedAt).Skip(page.Skip).Take(page.Size)
                join b in db.Branches on new { e.TenantId, e.BranchId } equals new { b.TenantId, BranchId = b.Id }
                join u in db.Users on e.CreatedByUserId equals u.Id into us from u in us.DefaultIfEmpty()
                orderby e.EntryDate descending, e.CreatedAt descending
                select new VoucherListItem(e.Id, e.VoucherNo, e.VoucherType, e.EntryDate, e.Narration, e.Reference, e.Amount, e.Status,
                    e.ReversalOfId != null, e.BranchId, b.Name, u != null ? u.FullName : null, e.CreatedAt))
            .ToListAsync(ct);
        return new PagedResult<VoucherListItem>(items, total, page.Number, page.Size);
    }

    public async Task<VoucherDetails> GetAsync(Guid id, CancellationToken ct = default)
    {
        var e = await db.JournalEntries.AsNoTracking().Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NotFound();
        if (!(await branches.GetAsync(ct)).Allows(e.BranchId)) throw NotFound();   // a record of another branch does not exist for this user

        var accountIds = e.Lines.Select(l => l.AccountId).Distinct().ToList();
        var accounts = await db.AccountNodes.AsNoTracking().Where(a => accountIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
        var branch = await db.Branches.Where(b => b.Id == e.BranchId).Select(b => b.Name).FirstAsync(ct);
        var createdBy = await db.Users.Where(u => u.Id == e.CreatedByUserId).Select(u => u.FullName).FirstOrDefaultAsync(ct);
        var linkIds = new[] { e.ReversalOfId, e.ReversedById }.OfType<Guid>().ToList();
        var links = await db.JournalEntries.Where(x => linkIds.Contains(x.Id)).Select(x => new VoucherRef(x.Id, x.VoucherNo)).ToListAsync(ct);
        return new VoucherDetails(e.Id, e.VoucherNo, e.VoucherType, e.EntryDate, e.Narration, e.Reference, e.Amount, e.Status, e.BranchId, branch,
            e.SourceType, e.SourceId, createdBy, e.CreatedAt,
            links.FirstOrDefault(l => l.Id == e.ReversalOfId), links.FirstOrDefault(l => l.Id == e.ReversedById), e.ReversalReason,
            e.Status == JournalStatus.Posted && e.ReversalOfId is null && IsUserReversible(e.SourceType),
            e.Lines.OrderBy(l => l.LineNo).Select(l => new VoucherLine(l.LineNo, l.AccountId, accounts[l.AccountId].Code, accounts[l.AccountId].Name, l.Debit, l.Credit, l.Narration)).ToList());
    }

    /// <summary>Everything the A4 voucher print needs (eas-accounts' day book voucher print).</summary>
    public async Task<VoucherPrint> PrintAsync(Guid id, CancellationToken ct = default)
    {
        var voucher = await GetAsync(id, ct);
        var tenantId = tenant.TenantId ?? throw new TenantContextMissingException();
        var company = await db.Tenants.AsNoTracking().Where(t => t.Id == tenantId).Select(t => t.Name).FirstOrDefaultAsync(ct) ?? "";
        var branch = await db.Branches.AsNoTracking().FirstAsync(b => b.Id == voucher.BranchId, ct);
        var showBalance = await db.AccountControlSettings.AsNoTracking().Select(s => s.DayBookPrintBalance).FirstOrDefaultAsync(ct);
        IReadOnlyDictionary<Guid, decimal> lineBalances = new Dictionary<Guid, decimal>();
        if (showBalance)
        {
            var all = await balances.ClosingAsync(null, (await branches.GetAsync(ct)).AllowedIds, ct);
            lineBalances = voucher.Lines.Select(l => l.AccountId).Distinct().ToDictionary(a => a, a => all.GetValueOrDefault(a));
        }
        var address = string.Join(", ", new[] { branch.Address, branch.City }.Where(x => !string.IsNullOrWhiteSpace(x)));
        return new VoucherPrint(company, branch.Name, address.Length > 0 ? address : null, branch.Phone, voucher, showBalance, lineBalances);
    }

    public async Task<Guid> PostAsync(SaveVoucherCommand command, CancellationToken ct = default)
    {
        if (!VoucherTypes.Manual.Contains(command.VoucherType))
            throw ProblemException.BadRequest(AccountsErrors.VoucherInvalid, "Choose a voucher type.");
        var lines = command.Lines;
        if (command.VoucherType == VoucherTypes.Opening) lines = await BalanceOpeningAsync(lines, ct);
        await EnsureTypeRulesAsync(command.VoucherType, lines, ct);
        return await posting.PostAsync(new PostVoucherCommand(command.VoucherType, command.BranchId, command.Date, command.Narration, lines, command.Reference), ct);
    }

    public async Task<Guid> ReverseAsync(Guid id, DateOnly date, string reason, CancellationToken ct = default)
    {
        var source = await db.JournalEntries.Where(e => e.Id == id).Select(e => new { e.SourceType }).FirstOrDefaultAsync(ct) ?? throw NotFound();
        if (!IsUserReversible(source.SourceType))
            throw new ProblemException(409, AccountsErrors.VoucherFromDocument, "This voucher was posted by a document. Reverse the document instead.");
        return await posting.ReverseAsync(id, date, reason, ct);
    }

    /// <summary>Opening balances need only one side: the rest goes to the opening balances account.</summary>
    private async Task<IReadOnlyList<PostLine>> BalanceOpeningAsync(IReadOnlyList<PostLine> lines, CancellationToken ct)
    {
        var difference = lines.Sum(l => Math.Round(l.Debit, 2, MidpointRounding.AwayFromZero) - Math.Round(l.Credit, 2, MidpointRounding.AwayFromZero));
        if (difference == 0) return lines;
        var equity = await mappings.ResolveAsync(AccountMappingKeys.OpeningBalanceEquity, ct);
        return [.. lines, difference > 0 ? PostLine.Cr(equity.Id, difference) : PostLine.Dr(equity.Id, -difference)];
    }

    /// <summary>A receipt puts money into cash/bank, a payment takes it out, a transfer stays between them.</summary>
    private async Task EnsureTypeRulesAsync(string type, IReadOnlyList<PostLine> lines, CancellationToken ct)
    {
        if (type is VoucherTypes.Journal or VoucherTypes.Opening) return;
        var ids = lines.Select(l => l.AccountId).Distinct().ToList();
        var types = await db.AccountNodes.AsNoTracking().Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.Type, ct);
        AccountType? Of(PostLine l) => types.TryGetValue(l.AccountId, out var t) ? t : null;
        bool All(Func<PostLine, bool> side, params AccountType[] allowed) => lines.Where(side).All(l => Of(l) is { } t && allowed.Contains(t));
        static bool Debits(PostLine l) => l.Debit > 0;
        static bool Credits(PostLine l) => l.Credit > 0;

        var problem = type switch
        {
            VoucherTypes.CashReceipt when !All(Debits, AccountType.Cash) => "A cash receipt debits a cash account.",
            VoucherTypes.CashPayment when !All(Credits, AccountType.Cash) => "A cash payment credits a cash account.",
            VoucherTypes.BankReceipt when !All(Debits, AccountType.Bank) => "A bank receipt debits a bank account.",
            VoucherTypes.BankPayment when !All(Credits, AccountType.Bank) => "A bank payment credits a bank account.",
            VoucherTypes.Contra when !All(_ => true, AccountType.Cash, AccountType.Bank) => "A transfer uses only cash and bank accounts.",
            _ => null,
        };
        if (problem is not null) throw ProblemException.BadRequest(AccountsErrors.VoucherInvalid, problem);
    }

    private static bool IsUserReversible(string? sourceType) => sourceType is null or VoucherSources.PartyOpening or VoucherSources.AccountOpening;
    private static ProblemException NotFound() => ProblemException.NotFound(AccountsErrors.VoucherNotFound, "Voucher not found.");
}

using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts.Chart;
using EAS.PropertyERP.Modules.Accounts.Control;
using EAS.PropertyERP.Modules.Accounts.Mappings;
using EAS.PropertyERP.Modules.Accounts.Posting;
using EAS.PropertyERP.Modules.Accounts.Reports;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Accounts.Parties;

/// <summary>
/// Customers, vendors, employees, scrap buyers, contractors. Creating one creates its ledger account under the head of
/// its type (employees also get an advances account) and posts the opening balance — all in one transaction.
/// One person, one account: extra roles never create a second ledger.
/// </summary>
public sealed class PartyService(
    AppDbContext db, ITenantContext tenant, IBranchScope branches, ChartService chart, AccountMappingService mappings,
    IPostingService posting, BalanceReader balances, IAuditLogger audit, IClock clock)
{
    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid ActorId => tenant.UserId ?? Guid.Empty;

    public async Task<IReadOnlyList<PartyItem>> ListAsync(PartyType? role, CancellationToken ct = default)
    {
        var access = await branches.GetAsync(ct);
        var visible = access.VisibleIds;
        var query = db.Parties.AsNoTracking().Where(p => p.BranchId == null || visible.Contains(p.BranchId.Value));
        if (role is { } r)
        {
            var flag = RoleOf(r);
            query = query.Where(p => (p.Roles & flag) == flag);
        }
        var parties = await query.OrderBy(p => p.Name).ToListAsync(ct);
        return await MapAsync(parties, visible, ct);
    }

    public async Task<PartyItem> GetAsync(Guid id, CancellationToken ct = default)
    {
        var party = await FindAsync(id, ct);
        return (await MapAsync([party], (await branches.GetAsync(ct)).VisibleIds, ct))[0];
    }

    public Task<Guid> CreateAsync(CreatePartyCommand command, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        await AccountsLock.AcquireAsync(db, TenantId, "chart", ct);
        var profile = command.Profile;
        if (profile.BranchId is { } branchId) await branches.EnsureAllowedAsync(branchId, ct);

        var head = command.HeadId is { } headId ? await HeadAsync(command.Type, headId, ct) : await mappings.ResolveAsync(AccountMappingKeys.HeadFor(command.Type), ct);
        await EnsureNameFreeAsync(head.Id, profile.Name, null, ct);
        var party = new Party
        {
            Id = Uuid.New(), Code = await NextCodeAsync(ct), Type = command.Type, Roles = RolesOf(command.Type, command.Roles),
            CreatedAt = clock.UtcNow, CreatedByUserId = ActorId,
        };
        Apply(party, profile);
        var ledger = await chart.AddAsync(head, party.Name, party.NameUr, null, true, party.Id, ct);
        party.LedgerAccountId = ledger.Id;
        await chart.ApplyDetailsAsync(ledger, DetailsOf(command.Details, profile), ct);
        if (command.Type == PartyType.Employee)
        {
            var advances = await mappings.ResolveAsync(AccountMappingKeys.EmployeeAdvancesHead, ct);
            await EnsureNameFreeAsync(advances.Id, profile.Name, null, ct);
            party.AdvanceAccountId = (await chart.AddAsync(advances, party.Name, party.NameUr, null, true, party.Id, ct)).Id;
        }
        db.Parties.Add(party);
        await db.SaveChangesAsync(ct);

        if (command.OpeningBalance != 0)
        {
            var equity = await mappings.ResolveAsync(AccountMappingKeys.OpeningBalanceEquity, ct);
            var amount = Math.Abs(command.OpeningBalance);
            PostLine[] lines = command.OpeningBalance > 0
                ? [PostLine.Dr(party.LedgerAccountId, amount), PostLine.Cr(equity.Id, amount)]
                : [PostLine.Dr(equity.Id, amount), PostLine.Cr(party.LedgerAccountId, amount)];
            await posting.PostAsync(new PostVoucherCommand(VoucherTypes.Opening, party.BranchId, command.OpeningDate ?? BusinessDate.Of(clock.UtcNow),
                $"Opening balance: {party.Name}", lines, SourceType: VoucherSources.PartyOpening, SourceId: party.Id), ct);
        }

        await audit.WriteAsync(new AuditEntry(AuditActions.PartyCreated, TenantId, ActorId, "Party", party.Id,
            new { party.Code, party.Name, party.Type, command.OpeningBalance }), ct);
        return party.Id;
    }, ct);

    public Task UpdateAsync(Guid id, UpdatePartyCommand command, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        await AccountsLock.AcquireAsync(db, TenantId, "chart", ct);
        var party = await FindAsync(id, ct);
        if (command.Profile.BranchId is { } branchId && branchId != party.BranchId) await branches.EnsureAllowedAsync(branchId, ct);
        var accounts = await db.AccountNodes.Where(a => a.PartyId == id).ToListAsync(ct);
        var name = command.Profile.Name.Trim();

        var ledger = accounts.First(a => a.Id == party.LedgerAccountId);
        var oldHead = ledger.ParentId;
        if (command.HeadId is { } headId && headId != ledger.ParentId)
            await chart.MoveLeafAsync(ledger, await HeadAsync(party.Type, headId, ct), ct);
        foreach (var account in accounts.Where(a => a.Name != name || a.ParentId != oldHead && a.Id == ledger.Id))
            await EnsureNameFreeAsync(account.ParentId!.Value, name, account.Id, ct);

        var before = new { party.Name, party.Roles, party.IsActive, party.CreditLimit, party.CreditDays, Head = oldHead };
        Apply(party, command.Profile);
        party.Roles = RolesOf(party.Type, command.Roles);
        party.IsActive = command.IsActive;
        foreach (var account in accounts) (account.Name, account.NameUr, account.IsActive) = (party.Name, party.NameUr, party.IsActive);
        if (command.Details is not null) await chart.ApplyDetailsAsync(ledger, DetailsOf(command.Details, command.Profile), ct);
        else (ledger.ContactPerson, ledger.Phone, ledger.Ntn, ledger.Strn, ledger.Address, ledger.CreditLimit) =
            (party.ContactPerson, party.Phone, party.Ntn, party.Strn, party.Address, party.CreditLimit);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.PartyUpdated, TenantId, ActorId, "Party", id,
            new { before, after = new { party.Name, party.Roles, party.IsActive, party.CreditLimit, party.CreditDays, Head = ledger.ParentId } }), ct);
    }, ct);

    public Task DeleteAsync(Guid id, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var party = await FindAsync(id, ct);
        var accounts = await db.AccountNodes.Where(a => a.PartyId == id).ToListAsync(ct);
        var accountIds = accounts.Select(a => a.Id).ToList();
        if (await db.JournalLines.AnyAsync(l => accountIds.Contains(l.AccountId), ct))
            throw new ProblemException(409, AccountsErrors.PartyInUse, "This party has ledger entries. Deactivate it instead.");
        if (await db.Purchases.AnyAsync(p => p.VendorPartyId == id, ct) || await db.PurchaseOrders.AnyAsync(o => o.VendorPartyId == id, ct))
            throw new ProblemException(409, AccountsErrors.PartyInUse, "This party has purchases. Deactivate it instead.");
        if (await db.SaleInvoices.AnyAsync(s => s.CustomerPartyId == id, ct))
            throw new ProblemException(409, AccountsErrors.PartyInUse, "This party has sales invoices. Deactivate it instead.");
        db.Parties.Remove(party);
        await db.SaveChangesAsync(ct);
        db.AccountNodes.RemoveRange(accounts);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.PartyDeleted, TenantId, ActorId, "Party", id, new { party.Code, party.Name }), ct);
    }, ct);

    /// <summary>Heads a party of this type can be filed under (active groups of its kind with room for an account). Default first.</summary>
    public async Task<IReadOnlyList<AccountHeadOption>> HeadsAsync(PartyType type, CancellationToken ct = default)
    {
        var kind = AccountHeadTypes.ForParty(type);
        var nodes = await db.AccountNodes.AsNoTracking().ToListAsync(ct);
        var byId = nodes.ToDictionary(n => n.Id);
        var mapped = await db.AccountMappings.AsNoTracking().Where(m => m.Key == AccountMappingKeys.HeadFor(type)).Select(m => (Guid?)m.AccountId).FirstOrDefaultAsync(ct);
        var settings = await AccountControlStore.LoadAsync(db, ct);
        var structure = new AccountStructure(nodes.Select(NodeShape.Of), settings);
        return nodes.Where(n => IsHeadFor(n, kind) && (!settings.IsActive || structure.AccountIssueUnder(n.Id) is null))
            .OrderByDescending(n => n.Id == mapped).ThenBy(n => n.Code)
            .Select(n => new AccountHeadOption(n.Id, n.Code, n.Name, ChartService.PathOf(n, byId), n.Id == mapped))
            .ToList();
    }

    /// <summary>The party's form options with its contact details from the profile, so the ledger account carries both.</summary>
    private static AccountDetails DetailsOf(AccountDetails? d, PartyProfile p) => (d ?? new AccountDetails()) with
    {
        ContactPerson = p.ContactPerson, Phone = p.Phone, Ntn = p.Ntn, Strn = p.Strn, Address = p.Address, CreditLimit = p.CreditLimit,
    };

    private async Task<AccountNode> HeadAsync(PartyType type, Guid headId, CancellationToken ct)
    {
        var head = await db.AccountNodes.FirstOrDefaultAsync(n => n.Id == headId, ct);
        if (head is null || !IsHeadFor(head, AccountHeadTypes.ForParty(type)))
            throw ProblemException.BadRequest(AccountsErrors.PartyHeadInvalid, "Choose an active head of this party's kind (e.g. a customers head for a customer).");
        return head;
    }

    private static bool IsHeadFor(AccountNode n, AccountType kind) =>
        n is { IsPostable: false, IsActive: true } && n.Type == kind && n.Level + 1 >= AccountNode.MinPostableLevel && n.Level + 1 <= AccountNode.MaxLevel;

    private async Task<Party> FindAsync(Guid id, CancellationToken ct)
    {
        var party = await db.Parties.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (party is null || (party.BranchId is { } b && !(await branches.GetAsync(ct)).Allows(b)))
            throw ProblemException.NotFound(AccountsErrors.PartyNotFound, "Party not found.");
        return party;
    }

    private async Task<IReadOnlyList<PartyItem>> MapAsync(IReadOnlyList<Party> parties, IReadOnlyList<Guid> visible, CancellationToken ct)
    {
        var own = await balances.ClosingAsync(null, visible, ct);
        var ledgerIds = parties.Select(p => p.LedgerAccountId).ToList();
        var ledgers = parties.Count > 50
            ? await db.AccountNodes.AsNoTracking().Where(a => a.PartyId != null).Select(a => new { a.Id, a.Code, a.ParentId }).ToDictionaryAsync(a => a.Id, ct)
            : await db.AccountNodes.AsNoTracking().Where(a => ledgerIds.Contains(a.Id)).Select(a => new { a.Id, a.Code, a.ParentId }).ToDictionaryAsync(a => a.Id, ct);
        var headIds = ledgers.Values.Select(a => a.ParentId!.Value).Distinct().ToList();
        var heads = await db.AccountNodes.AsNoTracking().Where(a => headIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.Name, ct);
        return parties.Select(p => new PartyItem(p.Id, p.Code, p.Type, RoleList(p.Roles), p.Name, p.NameUr, p.ContactPerson, p.Phone, p.WhatsApp, p.Email, p.Cnic,
            p.Ntn, p.Strn, p.Address, p.City, p.CreditLimit, p.CreditDays, p.Notes, p.BranchId, p.LedgerAccountId, ledgers[p.LedgerAccountId].Code,
            ledgers[p.LedgerAccountId].ParentId!.Value, heads[ledgers[p.LedgerAccountId].ParentId!.Value], p.AdvanceAccountId,
            p.IsActive, own.GetValueOrDefault(p.LedgerAccountId) + (p.AdvanceAccountId is { } a ? own.GetValueOrDefault(a) : 0))).ToList();
    }

    private async Task EnsureNameFreeAsync(Guid headId, string name, Guid? exceptId, CancellationToken ct)
    {
        name = name.Trim();
        if (await db.AccountNodes.AnyAsync(n => n.ParentId == headId && n.Name == name && n.Id != exceptId, ct))
            throw new ProblemException(409, AccountsErrors.PartyNameTaken, "A party with this name already exists. Add the area or phone to tell them apart.");
    }

    private async Task<string> NextCodeAsync(CancellationToken ct)
    {
        var last = await db.Parties.OrderByDescending(p => p.Code.Length).ThenByDescending(p => p.Code).Select(p => p.Code).FirstOrDefaultAsync(ct);
        return $"P-{(last is null ? 1 : int.Parse(last[2..]) + 1):00000}";
    }

    private static void Apply(Party p, PartyProfile c)
    {
        (p.Name, p.NameUr, p.ContactPerson) = (c.Name.Trim(), Clean(c.NameUr), Clean(c.ContactPerson));
        (p.Phone, p.WhatsApp, p.Email) = (Clean(c.Phone), Clean(c.WhatsApp), Clean(c.Email));
        (p.Cnic, p.Ntn, p.Strn) = (Clean(c.Cnic), Clean(c.Ntn), Clean(c.Strn));
        (p.Address, p.City, p.Notes) = (Clean(c.Address), Clean(c.City), Clean(c.Notes));
        (p.CreditLimit, p.CreditDays, p.BranchId) = (c.CreditLimit, c.CreditDays, c.BranchId);
    }

    private static PartyRoles RoleOf(PartyType type) => (PartyRoles)(1 << ((int)type - 1));
    private static PartyRoles RolesOf(PartyType type, IReadOnlyList<PartyType> others) => others.Aggregate(RoleOf(type), (all, t) => all | RoleOf(t));
    private static IReadOnlyList<PartyType> RoleList(PartyRoles roles) => Enum.GetValues<PartyType>().Where(t => roles.HasFlag(RoleOf(t))).ToList();
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

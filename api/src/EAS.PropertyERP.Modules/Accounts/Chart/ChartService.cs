using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts.Mappings;
using EAS.PropertyERP.Modules.Accounts.Posting;
using EAS.PropertyERP.Modules.Accounts.Reports;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Accounts.Chart;

/// <summary>
/// The chart of accounts tree. Levels 1–2 are fixed; tenants add groups from level 3 and accounts from level 4, as
/// deep as level 8. Type and nature come from the parent. Codes are assigned automatically.
/// </summary>
public sealed class ChartService(
    AppDbContext db, ITenantContext tenant, IBranchScope branches, BalanceReader balances, IAuditLogger audit, IClock clock,
    AccountMappingService mappings, IPostingService posting)
{
    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid ActorId => tenant.UserId ?? Guid.Empty;

    public async Task<IReadOnlyList<ChartNode>> TreeAsync(DateOnly? asOf, CancellationToken ct = default)
    {
        var nodes = await db.AccountNodes.AsNoTracking().OrderBy(n => n.Code).ToListAsync(ct);
        var access = await branches.GetAsync(ct);
        var own = await balances.ClosingAsync(asOf, access.VisibleIds, ct);
        var total = BalanceReader.RollUp(nodes, own);
        return nodes.Select(n => Map(n, total.GetValueOrDefault(n.Id))).ToList();
    }

    public async Task<ChartNode> GetAsync(Guid id, CancellationToken ct = default) =>
        (await TreeAsync(null, ct)).FirstOrDefault(n => n.Id == id) ?? throw NotFound();

    /// <summary>Accounts postings accept, for pickers. Party accounts of other branches are left out.</summary>
    public async Task<IReadOnlyList<AccountOption>> OptionsAsync(IReadOnlyList<AccountType>? types, CancellationToken ct = default)
    {
        var nodes = await db.AccountNodes.AsNoTracking().ToListAsync(ct);
        var byId = nodes.ToDictionary(n => n.Id);
        var allowed = (await branches.GetAsync(ct)).AllowedIds;
        var hidden = (await db.Parties.AsNoTracking().Where(p => p.BranchId != null && !allowed.Contains(p.BranchId.Value)).Select(p => p.Id).ToListAsync(ct)).ToHashSet();
        return nodes
            .Where(n => n is { IsPostable: true, IsActive: true, IsFrozen: false } && (types is null || types.Count == 0 || types.Contains(n.Type)))
            .Where(n => n.PartyId is null || !hidden.Contains(n.PartyId.Value))
            .OrderBy(n => n.Code)
            .Select(n => new AccountOption(n.Id, n.Code, n.Name, n.Type, n.Nature, PathOf(n, byId), n.PartyId))
            .ToList();
    }

    public Task<Guid> CreateAsync(CreateAccountCommand command, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        await AccountsLock.AcquireAsync(db, TenantId, "chart", ct);
        var parent = await db.AccountNodes.FirstOrDefaultAsync(n => n.Id == command.ParentId, ct)
            ?? throw ProblemException.BadRequest(AccountsErrors.AccountParentInvalid, "Choose a group for the account.");
        var node = await AddAsync(parent, command.Name, command.NameUr, command.Description, command.IsPostable, null, ct, command.Type);
        if (command.OpeningBalance != 0)
        {
            if (!command.IsPostable) throw ProblemException.BadRequest(AccountsErrors.AccountNotPostable, "A group has no balance of its own.");
            var equity = await mappings.ResolveAsync(AccountMappingKeys.OpeningBalanceEquity, ct);
            var amount = Math.Abs(command.OpeningBalance);
            PostLine[] lines = command.OpeningBalance > 0
                ? [PostLine.Dr(node.Id, amount), PostLine.Cr(equity.Id, amount)]
                : [PostLine.Dr(equity.Id, amount), PostLine.Cr(node.Id, amount)];
            await posting.PostAsync(new PostVoucherCommand(VoucherTypes.Opening, command.BranchId, command.OpeningDate ?? BusinessDate.Of(clock.UtcNow),
                $"Opening balance: {node.Name}", lines, SourceType: VoucherSources.AccountOpening, SourceId: node.Id), ct);
        }
        await audit.WriteAsync(new AuditEntry(AuditActions.AccountCreated, TenantId, ActorId, "AccountNode", node.Id,
            new { node.Code, node.Name, node.Type, command.OpeningBalance }), ct);
        return node.Id;
    }, ct);

    /// <summary>Adds a node under a group; the caller holds the chart lock. Used for party accounts too.</summary>
    internal async Task<AccountNode> AddAsync(AccountNode parent, string name, string? nameUr, string? description, bool postable, Guid? partyId, CancellationToken ct,
        AccountType? type = null)
    {
        if (parent.IsPostable) throw ProblemException.BadRequest(AccountsErrors.AccountParentInvalid, "An account cannot have accounts under it. Choose a group.");
        var level = parent.Level + 1;
        if (level < (postable ? AccountNode.MinPostableLevel : AccountNode.MinPostableLevel - 1))
            throw ProblemException.BadRequest(AccountsErrors.AccountParentInvalid,
                postable ? "Accounts go under a main group (level 3) or deeper." : "The first two levels are fixed. Add groups under level 2 or deeper.");
        // A group on the last level could never hold an account.
        if (level > (postable ? AccountNode.MaxLevel : AccountNode.MaxLevel - 1))
            throw ProblemException.BadRequest(AccountsErrors.AccountTooDeep, $"The chart can be {AccountNode.MaxLevel} levels deep.");
        name = name.Trim();
        var nodeType = TypeUnder(parent, postable ? null : type);
        await EnsureNameFreeAsync(parent.Id, name, null, ct);

        var siblings = await db.AccountNodes.AsNoTracking().Where(n => n.ParentId == parent.Id).ToListAsync(ct);
        var node = new AccountNode
        {
            Id = Uuid.New(), ParentId = parent.Id, Level = level, Code = new ChartCodes(siblings).Next(parent, postable), Name = name,
            NameUr = Clean(nameUr), Description = Clean(description), Nature = parent.Nature, Type = nodeType, IsPostable = postable,
            PartyId = partyId, CreatedAt = clock.UtcNow, CreatedByUserId = ActorId,
        };
        db.AccountNodes.Add(node);
        await db.SaveChangesAsync(ct);
        return node;
    }

    public async Task UpdateAsync(Guid id, UpdateAccountCommand command, CancellationToken ct = default)
    {
        var node = await FindAsync(id, ct);
        var name = command.Name.Trim();
        if (node.PartyId is not null && (name != node.Name || command.IsActive != node.IsActive))
            throw ProblemException.BadRequest(AccountsErrors.AccountParty, "This account belongs to a party. Change its name or status on the party.");
        if (node.Level <= 2 && (!command.IsActive || command.IsFrozen))
            throw ProblemException.BadRequest(AccountsErrors.AccountSystem, "The first two levels are always active.");
        if (!command.IsActive && node.IsActive)
        {
            if (await db.AccountMappings.AnyAsync(m => m.AccountId == id, ct)) throw Mapped();
            if (!node.IsPostable && await db.AccountNodes.AnyAsync(n => n.ParentId == id && n.IsActive, ct))
                throw new ProblemException(409, AccountsErrors.AccountInUse, "Deactivate the accounts under this group first.");
        }
        if (name != node.Name) await EnsureNameFreeAsync(node.ParentId, name, id, ct);
        if (command.Type is { } type && type != node.Type)
        {
            if (node.IsPostable || node.IsSystem)
                throw ProblemException.BadRequest(AccountsErrors.AccountTypeInvalid, "Only a group you added can change its kind.");
            var parent = await db.AccountNodes.AsNoTracking().FirstAsync(n => n.Id == node.ParentId, ct);
            if (parent.Type != AccountType.General)
                throw ProblemException.BadRequest(AccountsErrors.AccountTypeInvalid, "This group takes its kind from the group above it.");
            if (await db.AccountNodes.AnyAsync(n => n.ParentId == id, ct))
                throw new ProblemException(409, AccountsErrors.AccountInUse, "Move or delete the accounts under this group before changing its kind.");
            node.Type = TypeUnder(parent, type);
        }

        var before = Snapshot(node);
        (node.Name, node.NameUr, node.Description) = (name, Clean(command.NameUr), Clean(command.Description));
        (node.IsActive, node.IsFrozen) = (command.IsActive, node.IsPostable && command.IsFrozen);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.AccountUpdated, TenantId, ActorId, "AccountNode", id, new { before, after = Snapshot(node) }), ct);
    }

    /// <summary>Moves a node (with everything under it) to another group of the same nature. Codes follow the new place; history stays.</summary>
    public Task MoveAsync(Guid id, Guid newParentId, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        await AccountsLock.AcquireAsync(db, TenantId, "chart", ct);
        var all = await db.AccountNodes.ToListAsync(ct);
        var byId = all.ToDictionary(n => n.Id);
        if (!byId.TryGetValue(id, out var node)) throw NotFound();
        if (node.IsSystem) throw ProblemException.BadRequest(AccountsErrors.AccountSystem, "Standard accounts cannot be moved.");
        if (!byId.TryGetValue(newParentId, out var parent) || parent.IsPostable || parent.Nature != node.Nature)
            throw ProblemException.BadRequest(AccountsErrors.AccountParentInvalid, "Choose a group of the same category.");
        if (parent.Id == node.ParentId) return;
        var moving = Descendants(node, all);
        // A group under a General group keeps its own kind; under a typed group everything takes that group's kind.
        var newType = parent.Type == AccountType.General && !node.IsPostable ? node.Type : parent.Type;
        if (node.PartyId is not null && parent.Type != node.Type)
            throw ProblemException.BadRequest(AccountsErrors.AccountParty, "A party's account goes under a head of its own kind (customers under a customers head…).");
        if (moving.Any(n => n.PartyId is not null && n.Type != newType))
            throw ProblemException.BadRequest(AccountsErrors.AccountParty, "Parties' accounts are under this group. Move it under a head of the same kind.");
        if (moving.Contains(parent)) throw ProblemException.BadRequest(AccountsErrors.AccountParentInvalid, "A group cannot be moved under itself.");
        var level = parent.Level + 1;
        if (level < (node.IsPostable ? AccountNode.MinPostableLevel : AccountNode.MinPostableLevel - 1) || moving.Max(n => n.Level) - node.Level + level > AccountNode.MaxLevel)
            throw ProblemException.BadRequest(AccountsErrors.AccountTooDeep, "The accounts under it would be too deep or too high in the chart.");
        if (all.Any(n => n.ParentId == parent.Id && string.Equals(n.Name, node.Name, StringComparison.OrdinalIgnoreCase))) throw NameTaken();

        var before = new { node.Code, parent = byId[node.ParentId!.Value].Name };
        var (oldCode, shift) = (node.Code, level - node.Level);
        var newCode = new ChartCodes(all).Next(parent, node.IsPostable);
        node.ParentId = parent.Id;
        foreach (var n in moving)
        {
            n.Code = newCode + n.Code[oldCode.Length..];
            n.Level += shift;
        }
        // Under a typed head everything takes its kind; a leaf under a General group becomes General. Typed groups inside keep theirs.
        if (newType != node.Type)
        {
            if (newType == AccountType.General) node.Type = newType;
            else foreach (var n in moving.Where(n => n.PartyId is null)) n.Type = newType;
        }
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.AccountMoved, TenantId, ActorId, "AccountNode", id,
            new { before, after = new { node.Code, parent = parent.Name } }), ct);
    }, ct);

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var node = await FindAsync(id, ct);
        if (node.IsSystem) throw ProblemException.BadRequest(AccountsErrors.AccountSystem, "Standard accounts cannot be deleted. Deactivate the ones you don't use.");
        if (node.PartyId is not null) throw ProblemException.BadRequest(AccountsErrors.AccountParty, "This account belongs to a party. Delete the party instead.");
        if (await db.AccountNodes.AnyAsync(n => n.ParentId == id, ct)) throw new ProblemException(409, AccountsErrors.AccountInUse, "This group still has accounts under it.");
        if (await db.AccountMappings.AnyAsync(m => m.AccountId == id, ct)) throw Mapped();
        if (await db.JournalLines.AnyAsync(l => l.AccountId == id, ct))
            throw new ProblemException(409, AccountsErrors.AccountInUse, "This account has ledger entries. Deactivate it instead.");
        db.AccountNodes.Remove(node);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.AccountDeleted, TenantId, ActorId, "AccountNode", id, Snapshot(node)), ct);
    }

    /// <summary>Moves a party's leaf account under another head; the caller holds the chart lock and checks the head and the name.</summary>
    internal async Task MoveLeafAsync(AccountNode account, AccountNode head, CancellationToken ct)
    {
        var siblings = await db.AccountNodes.AsNoTracking().Where(n => n.ParentId == head.Id).ToListAsync(ct);
        (account.ParentId, account.Level, account.Code) = (head.Id, head.Level + 1, new ChartCodes(siblings).Next(head, true));
        await db.SaveChangesAsync(ct);
    }

    /// <summary>The kind a new node gets under this parent: chosen under a General group (groups only), inherited otherwise.</summary>
    private static AccountType TypeUnder(AccountNode parent, AccountType? chosen)
    {
        if (parent.Type != AccountType.General)
        {
            if (chosen is { } c && c != parent.Type)
                throw ProblemException.BadRequest(AccountsErrors.AccountTypeInvalid, "This group takes its kind from the group above it.");
            return parent.Type;
        }
        var type = chosen ?? AccountType.General;
        if (!AccountHeadTypes.AllowedFor(parent.Nature).Contains(type))
            throw ProblemException.BadRequest(AccountsErrors.AccountTypeInvalid, $"A {parent.Nature.ToString().ToLowerInvariant()} group cannot hold {type} accounts.");
        return type;
    }

    internal async Task EnsureNameFreeAsync(Guid? parentId, string name, Guid? exceptId, CancellationToken ct)
    {
        if (await db.AccountNodes.AnyAsync(n => n.ParentId == parentId && n.Name == name && n.Id != exceptId, ct)) throw NameTaken();
    }

    internal static string PathOf(AccountNode node, IReadOnlyDictionary<Guid, AccountNode> byId)
    {
        var parts = new List<string>();
        for (var p = node.ParentId; p is { } id && byId.TryGetValue(id, out var parent); p = parent.ParentId) parts.Insert(0, parent.Name);
        return string.Join(" › ", parts);
    }

    private static HashSet<AccountNode> Descendants(AccountNode root, IReadOnlyList<AccountNode> all)
    {
        var children = all.ToLookup(n => n.ParentId);
        var found = new HashSet<AccountNode>();
        void Visit(AccountNode n)
        {
            found.Add(n);
            foreach (var c in children[n.Id]) Visit(c);
        }
        Visit(root);
        return found;
    }

    private async Task<AccountNode> FindAsync(Guid id, CancellationToken ct) =>
        await db.AccountNodes.FirstOrDefaultAsync(n => n.Id == id, ct) ?? throw NotFound();

    private static ChartNode Map(AccountNode n, decimal balance) => new(n.Id, n.ParentId, n.Level, n.Code, n.Name, n.NameUr, n.Description,
        n.Nature, n.Type, n.IsPostable, n.IsSystem, n.IsActive, n.IsFrozen, n.PartyId, balance);

    private static object Snapshot(AccountNode n) => new { n.Code, n.Name, n.NameUr, n.Description, n.Type, n.IsActive, n.IsFrozen };
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static ProblemException NotFound() => ProblemException.NotFound(AccountsErrors.AccountNotFound, "Account not found.");
    private static ProblemException NameTaken() => new(409, AccountsErrors.AccountNameTaken, "This group already has an account with this name.");
    private static ProblemException Mapped() => new(409, AccountsErrors.AccountMapped, "Postings use this account (Account mappings). Point the mapping elsewhere first.");
}

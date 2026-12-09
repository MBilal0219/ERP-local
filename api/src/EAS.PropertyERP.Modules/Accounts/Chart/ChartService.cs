using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts.Control;
using EAS.PropertyERP.Modules.Accounts.Mappings;
using EAS.PropertyERP.Modules.Accounts.Posting;
using EAS.PropertyERP.Modules.Accounts.Reports;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Accounts.Chart;

/// <summary>
/// The chart of accounts tree. Levels 1–2 are fixed; tenants add groups from level 3 and accounts from level 4, as
/// deep as level 8. Type and nature come from the parent. Codes are assigned automatically.
/// </summary>
public sealed partial class ChartService(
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
        var structure = new AccountStructure(nodes.Select(NodeShape.Of), await AccountControlStore.LoadAsync(db, ct));
        var salePersons = (await db.AccountSalePersons.AsNoTracking().OrderBy(x => x.Position).ToListAsync(ct)).ToLookup(x => x.AccountId, x => x.SalePersonAccountId);
        return nodes.Select(n => Map(n, total.GetValueOrDefault(n.Id), structure.PlaceOf(n.Id).Role, salePersons[n.Id].ToList())).ToList();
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
        var node = await AddAsync(parent, command.Name, command.NameUr, command.Description, command.IsPostable, null, ct, command.Type, command.IsControl);
        if (!node.IsPostable)
        {
            if (node.IsControl) node.BalanceType = command.BalanceType ?? AccountHeadTypes.BalanceTypeOf(node.Type);
            node.IsCoaItem = command.IsCoaItem;
        }
        if (command.Details is not null)
        {
            if (!node.IsPostable) throw ProblemException.BadRequest(AccountsErrors.AccountDetailsInvalid, "Only accounts take these details.");
            await ApplyDetailsAsync(node, command.Details, ct);
        }
        await db.SaveChangesAsync(ct);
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
        AccountType? type = null, bool? isControl = null)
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

        var all = await db.AccountNodes.AsNoTracking().ToListAsync(ct);
        var settings = await AccountControlStore.LoadAsync(db, ct);
        var shapes = all.Select(NodeShape.Of).ToList();
        // Under a category a new group is a control (head) unless asked for a category grouping; below a control it never is.
        var underControl = new AccountStructure(shapes, settings).PlaceOf(parent.Id).ControlId is not null;
        var node = new AccountNode
        {
            Id = Uuid.New(), ParentId = parent.Id, Level = level, Code = new ChartCodes(all.Where(n => n.ParentId == parent.Id).ToList()).Next(parent, postable), Name = name,
            NameUr = Clean(nameUr), Description = Clean(description), Nature = parent.Nature, Type = nodeType, IsPostable = postable,
            IsControl = !postable && (isControl ?? !underControl), PartyId = partyId, CreatedAt = clock.UtcNow, CreatedByUserId = ActorId,
        };
        if (node.IsControl) node.BalanceType = AccountHeadTypes.BalanceTypeOf(node.Type);
        if (settings.IsActive && new AccountStructure(shapes.Append(NodeShape.Of(node)), settings).FirstEnforced([node.Id]) is { } problem)
            throw ProblemException.BadRequest(AccountsErrors.AccountStructureInvalid, problem);
        db.AccountNodes.Add(node);
        await db.SaveChangesAsync(ct);
        return node;
    }

    public async Task UpdateAsync(Guid id, UpdateAccountCommand command, CancellationToken ct = default)
    {
        var node = await FindAsync(id, ct);
        var before = Snapshot(node);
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
        if (command.IsControl is { } control && control != node.IsControl)
        {
            if (node.IsPostable || node.IsSystem)
                throw ProblemException.BadRequest(AccountsErrors.AccountStructureInvalid, "Only a group you added can change its level.");
            var structure = await AccountControlStore.StructureAsync(db, ct);
            if (control && structure.PlaceOf(node.ParentId!.Value).ControlId is not null)
                throw ProblemException.BadRequest(AccountsErrors.AccountStructureInvalid, "A control cannot sit under another control.");
            var settings = await AccountControlStore.LoadAsync(db, ct);
            if (settings.IsActive)
            {
                var shapes = structure.Nodes.Select(n => n.Id == id ? n with { IsControl = control } : n).ToList();
                var after = new AccountStructure(shapes, settings);
                var subtree = shapes.Where(n => n.Id == id || IsBelow(n, id, after)).Select(n => n.Id);
                if (after.FirstEnforced(subtree) is { } problem) throw ProblemException.BadRequest(AccountsErrors.AccountStructureInvalid, problem);
            }
            node.IsControl = control;
            node.BalanceType = control ? AccountHeadTypes.BalanceTypeOf(node.Type) : DashboardBalanceType.None;
        }
        if (!node.IsPostable)
        {
            if (command.BalanceType is { } balanceType && node.IsControl) node.BalanceType = balanceType;
            if (command.IsCoaItem is { } coa) node.IsCoaItem = coa;
        }
        if (command.Details is not null)
        {
            if (!node.IsPostable) throw ProblemException.BadRequest(AccountsErrors.AccountDetailsInvalid, "Only accounts take these details.");
            await ApplyDetailsAsync(node, command.Details, ct);
        }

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
        var settings = await AccountControlStore.LoadAsync(db, ct);
        if (settings.IsActive)
        {
            var after = new AccountStructure(all.Select(n => n.Id == id ? NodeShape.Of(n) with { ParentId = parent.Id } : NodeShape.Of(n)), settings);
            if (after.FirstEnforced(moving.Select(n => n.Id)) is { } problem) throw ProblemException.BadRequest(AccountsErrors.AccountStructureInvalid, problem);
        }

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
        if (await db.AccountSalePersons.AnyAsync(x => x.SalePersonAccountId == id, ct))
            throw new ProblemException(409, AccountsErrors.AccountInUse, "Other accounts name this account as their sale person.");
        if (await db.JournalLines.AnyAsync(l => l.AccountId == id, ct))
            throw new ProblemException(409, AccountsErrors.AccountInUse, "This account has ledger entries. Deactivate it instead.");
        db.AccountNodes.Remove(node);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.AccountDeleted, TenantId, ActorId, "AccountNode", id, Snapshot(node)), ct);
    }

    /// <summary>
    /// Moves a node one place up or down among its siblings (groups among groups, accounts among accounts) by swapping
    /// codes with its neighbour; everything under both follows. Ids and the ledger do not change.
    /// </summary>
    public Task ReorderAsync(Guid id, bool up, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        await AccountsLock.AcquireAsync(db, TenantId, "chart", ct);
        var all = await db.AccountNodes.ToListAsync(ct);
        var node = all.FirstOrDefault(n => n.Id == id) ?? throw NotFound();
        if (node.ParentId is null) throw ProblemException.BadRequest(AccountsErrors.AccountSystem, "The categories keep their order.");
        var siblings = all.Where(n => n.ParentId == node.ParentId && n.IsPostable == node.IsPostable).OrderBy(n => n.Code, StringComparer.Ordinal).ToList();
        var index = siblings.IndexOf(node) + (up ? -1 : 1);
        if (index < 0 || index >= siblings.Count) return;
        var other = siblings[index];
        var (codeA, codeB) = (node.Code, other.Code);
        var a = Descendants(node, all).ToDictionary(n => n, n => n.Code);
        var b = Descendants(other, all).ToDictionary(n => n, n => n.Code);
        // Codes are unique: park both subtrees on temporary codes first.
        foreach (var n in a.Keys.Concat(b.Keys)) n.Code = "~" + n.Id.ToString("N");
        await db.SaveChangesAsync(ct);
        foreach (var (n, old) in a) n.Code = codeB + old[codeA.Length..];
        foreach (var (n, old) in b) n.Code = codeA + old[codeB.Length..];
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.AccountReordered, TenantId, ActorId, "AccountNode", id,
            new { before = new { Code = codeA }, after = new { Code = codeB }, swappedWith = other.Name }), ct);
    }, ct);

    /// <summary>Sets an account's sub account form details (class, country, currency, extra details, sale persons); the caller saves.</summary>
    internal async Task ApplyDetailsAsync(AccountNode node, AccountDetails d, CancellationToken ct)
    {
        static ProblemException Invalid(string message) => ProblemException.BadRequest(AccountsErrors.AccountDetailsInvalid, message);
        if (d.ClassId is { } classId && !await db.AccountClasses.AnyAsync(x => x.Id == classId, ct)) throw Invalid("Choose an account type from the list.");
        if (d.CountryId is { } countryId && !await db.Countries.AnyAsync(x => x.Id == countryId, ct)) throw Invalid("Choose a country from the list.");
        if (d.CurrencyId is { } currencyId && !await db.Currencies.AnyAsync(x => x.Id == currencyId, ct)) throw Invalid("Choose a currency from the list.");
        if (d.CreditLimit < 0) throw Invalid("The credit limit cannot be negative.");
        if (d.SalePercent is < 0 or > 100) throw Invalid("Sale % is between 0 and 100.");

        (node.ClassId, node.CountryId, node.CurrencyId) = (d.ClassId, d.CountryId, d.CurrencyId);
        (node.ContactPerson, node.Phone, node.Ntn, node.Strn, node.Address) = (Clean(d.ContactPerson), Clean(d.Phone), Clean(d.Ntn), Clean(d.Strn), Clean(d.Address));
        (node.CreditLimit, node.SalePercent) = (d.CreditLimit, d.SalePercent);

        var iban = Clean(d.Iban)?.Replace(" ", "").ToUpperInvariant();
        if (iban is not null && !IbanShape().IsMatch(iban)) throw Invalid("An IBAN is 15 to 34 letters and digits and starts with the country, e.g. PK36SCBL0000001123456702.");
        (node.BankBranch, node.BankAccountNo, node.Iban) = node.Type == AccountType.Bank ? (Clean(d.BankBranch), Clean(d.BankAccountNo), iban) : (null, null, null);

        var ids = (d.SalePersonIds ?? []).Distinct().ToList();
        if (ids.Count > 0)
        {
            var settings = await AccountControlStore.LoadAsync(db, ct);
            if (ids.Count > 1 && !settings.MultiSalePerson) throw Invalid("Only one sale person per account. Switch on multiple sale persons in Account Control.");
            if (ids.Contains(node.Id)) throw Invalid("An account cannot be its own sale person.");
            var controls = settings.SalePersonControls;
            if (controls.Count == 0) throw Invalid("Choose in Account Control which controls hold the sale persons first.");
            var structure = await AccountControlStore.StructureAsync(db, ct, settings);
            foreach (var spId in ids)
            {
                if (!structure.Contains(spId) || !structure[spId].IsPostable || structure.PlaceOf(spId).ControlId is not { } c || !controls.Contains(c))
                    throw Invalid("A sale person must be an account under one of the sale person controls.");
            }
        }
        var existing = await db.AccountSalePersons.Where(x => x.AccountId == node.Id).ToListAsync(ct);
        db.AccountSalePersons.RemoveRange(existing);
        await db.SaveChangesAsync(ct);
        db.AccountSalePersons.AddRange(ids.Select((spId, i) => new AccountSalePerson { AccountId = node.Id, SalePersonAccountId = spId, Position = i }));
    }

    /// <summary>Moves a party's leaf account under another head; the caller holds the chart lock and checks the head and the name.</summary>
    internal async Task MoveLeafAsync(AccountNode account, AccountNode head, CancellationToken ct)
    {
        var settings = await AccountControlStore.LoadAsync(db, ct);
        if (settings.IsActive && (await AccountControlStore.StructureAsync(db, ct, settings)).AccountIssueUnder(head.Id) is { } issue)
            throw ProblemException.BadRequest(AccountsErrors.AccountStructureInvalid, issue.Message);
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

    private static ChartNode Map(AccountNode n, decimal balance, AccountRole role, IReadOnlyList<Guid> salePersons) => new(n.Id, n.ParentId, n.Level, n.Code, n.Name,
        n.NameUr, n.Description, n.Nature, n.Type, n.IsPostable, n.IsSystem, n.IsActive, n.IsFrozen, n.PartyId, balance, role, n.IsControl, n.BalanceType, n.IsCoaItem,
        n.IsPostable ? new AccountDetails(n.ClassId, n.CountryId, n.CurrencyId, n.ContactPerson, n.Phone, n.Ntn, n.Strn, n.Address, n.CreditLimit, n.SalePercent, salePersons,
            n.BankBranch, n.BankAccountNo, n.Iban) : null);

    private static object Snapshot(AccountNode n) => new
    {
        n.Code, n.Name, n.NameUr, n.Description, n.Type, n.IsActive, n.IsFrozen, n.IsControl, n.BalanceType, n.IsCoaItem,
        n.ClassId, n.CountryId, n.CurrencyId, n.ContactPerson, n.Phone, n.Ntn, n.Strn, n.Address, n.CreditLimit, n.SalePercent,
        n.BankBranch, n.BankAccountNo, n.Iban,
    };

    [GeneratedRegex("^[A-Z]{2}[0-9]{2}[A-Z0-9]{11,30}$")]
    private static partial Regex IbanShape();

    private static bool IsBelow(NodeShape n, Guid ancestor, AccountStructure structure)
    {
        var seen = new HashSet<Guid>();
        for (var p = n.ParentId; p is { } pid && structure.Contains(pid) && seen.Add(pid); p = structure[pid].ParentId)
            if (pid == ancestor) return true;
        return false;
    }
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static ProblemException NotFound() => ProblemException.NotFound(AccountsErrors.AccountNotFound, "Account not found.");
    private static ProblemException NameTaken() => new(409, AccountsErrors.AccountNameTaken, "This group already has an account with this name.");
    private static ProblemException Mapped() => new(409, AccountsErrors.AccountMapped, "Postings use this account (Account mappings). Point the mapping elsewhere first.");
}

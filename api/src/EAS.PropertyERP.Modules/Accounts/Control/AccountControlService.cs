using System.Security.Cryptography;
using System.Text;
using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts.Chart;
using EAS.PropertyERP.Modules.Accounts.Reports;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Accounts.Control;

/// <summary>
/// Account Control (as in eas-accounts' Company Control Panel): the levels the chart uses, the sub account form options,
/// the Structure Designer's audits and history, and the migrations that make an existing chart fit new levels.
/// </summary>
public sealed class AccountControlService(
    AppDbContext db, ITenantContext tenant, IAuditLogger audit, IClock clock, BalanceReader balances, IBranchScope branches)
{
    public static readonly TimeSpan PreviewLifetime = TimeSpan.FromMinutes(30);
    private const string EntityType = "AccountControl";

    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid ActorId => tenant.UserId ?? Guid.Empty;

    public async Task<AccountControlItem> GetAsync(CancellationToken ct = default)
    {
        var saved = await db.AccountControlSettings.AsNoTracking().FirstOrDefaultAsync(ct);
        var s = saved ?? new AccountControlSettings();
        var by = s.UpdatedByUserId is { } userId ? await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.FullName).FirstOrDefaultAsync(ct) : null;
        return new AccountControlItem(saved is not null, s.IsActive, s.UseMainGroup, s.UseGroup, s.MaxGroupDepth, s.RequireAllEnabledLevels,
            s.AllowDirectAccountUnderControl, s.UseAccountClass, s.ShowExtraDetails, s.UseCountry, s.UseCurrency, s.SalePersonLabel ?? "Sale person",
            s.MultiSalePerson, s.SalePersonControls, s.DayBookPrintBalance, s.UpdatedAt, by);
    }

    public async Task SaveAsync(SaveAccountControlCommand c, CancellationToken ct = default)
    {
        static ProblemException Invalid(string message) => ProblemException.BadRequest(AccountsErrors.AccountControlInvalid, message);
        if (c.MaxGroupDepth is < 1 or > AccountControlSettings.MaxGroupDepthLimit) throw Invalid($"Group depth is 1 to {AccountControlSettings.MaxGroupDepthLimit}.");
        var controls = (c.SalePersonControlIds ?? []).Distinct().ToList();
        if (controls.Count > 0)
        {
            var structure = await AccountControlStore.StructureAsync(db, ct);
            if (controls.Any(id => !structure.Contains(id) || structure.PlaceOf(id).Role != AccountRole.Control))
                throw Invalid("Sale persons come from controls (heads). Choose controls only.");
        }
        var label = string.IsNullOrWhiteSpace(c.SalePersonLabel) ? null : c.SalePersonLabel.Trim();
        if (label?.Length > 50) throw Invalid("The sale person label is at most 50 characters.");

        var s = await db.AccountControlSettings.FirstOrDefaultAsync(ct);
        var before = s is null ? null : Snapshot(s);
        if (s is null) db.AccountControlSettings.Add(s = new AccountControlSettings { TenantId = TenantId });
        (s.IsActive, s.UseMainGroup, s.UseGroup, s.MaxGroupDepth) = (c.IsActive, c.UseMainGroup, c.UseGroup, c.MaxGroupDepth);
        (s.RequireAllEnabledLevels, s.AllowDirectAccountUnderControl) = (c.RequireAllEnabledLevels, c.AllowDirectAccountUnderControl);
        (s.UseAccountClass, s.ShowExtraDetails, s.UseCountry, s.UseCurrency) = (c.UseAccountClass, c.ShowExtraDetails, c.UseCountry, c.UseCurrency);
        (s.SalePersonLabel, s.MultiSalePerson, s.SalePersonControlIds) = (label, c.MultiSalePerson, controls.Count == 0 ? null : string.Join(',', controls));
        s.DayBookPrintBalance = c.DayBookPrintBalance;
        (s.UpdatedAt, s.UpdatedByUserId) = (clock.UtcNow, ActorId);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.AccountControlChanged, TenantId, ActorId, EntityType, TenantId, new { before, after = Snapshot(s) }), ct);
    }

    public async Task<StructureSummary> SummaryAsync(CancellationToken ct = default)
    {
        var settings = await AccountControlStore.LoadAsync(db, ct);
        var nodes = await db.AccountNodes.AsNoTracking().ToListAsync(ct);
        var structure = new AccountStructure(nodes.Select(NodeShape.Of), settings);
        var roles = nodes.ToLookup(n => structure.PlaceOf(n.Id).Role);
        var access = await branches.GetAsync(ct);
        var own = await balances.ClosingAsync(null, access.VisibleIds, ct);
        var total = BalanceReader.RollUp(nodes, own);
        var controls = roles[AccountRole.Control].ToList();
        var issues = structure.Issues().ToList();
        return new StructureSummary(
        [
            new(AccountRole.Category, "Category", roles[AccountRole.Category].Count(), true),
            new(AccountRole.Control, "Control", controls.Count, true),
            new(AccountRole.MainGroup, "Main group", roles[AccountRole.MainGroup].Count(), settings.UseMainGroup),
            new(AccountRole.Group, "Group / subgroup", roles[AccountRole.Group].Count(), settings.UseGroup),
            new(AccountRole.Account, "Account", roles[AccountRole.Account].Count(), true),
        ],
            issues.Count(i => !structure[i.NodeId].IsPostable), issues.Count(i => structure[i.NodeId].IsPostable),
            roles[AccountRole.Account].Count(), nodes.Where(n => n.IsPostable).Sum(n => own.GetValueOrDefault(n.Id)),
            controls.Where(n => n.BalanceType == DashboardBalanceType.Receivable).Sum(n => total.GetValueOrDefault(n.Id)),
            -controls.Where(n => n.BalanceType == DashboardBalanceType.Payable).Sum(n => total.GetValueOrDefault(n.Id)));
    }

    /// <summary>Hierarchy Audit: the groups that break the level rules (with control ON they could not be added now).</summary>
    public Task<IReadOnlyList<AuditCheck>> HierarchyAuditAsync(CancellationToken ct = default) => AuditAsync(false,
    [
        (AccountStructure.MissingParent, "Missing parents", "Groups whose parent does not exist."),
        (AccountStructure.Cycle, "Cycles", "Groups that end up under themselves."),
        (AccountStructure.ControlInControl, "Control inside a control", "A control (head) sits only under categories."),
        (AccountStructure.LevelDisabled, "Disabled or too deep levels", "Main groups or groups on a level Account Control has switched off."),
        (AccountStructure.KindMismatch, "Kind differs from the control", "Groups whose kind is not their control's kind."),
    ], ct);

    /// <summary>Posting Account Audit: accounts filed where the level rules do not allow.</summary>
    public Task<IReadOnlyList<AuditCheck>> PostingAuditAsync(CancellationToken ct = default) => AuditAsync(true,
    [
        (AccountStructure.UnderCategory, "Under a category", "Accounts with no control above them."),
        (AccountStructure.LevelDisabled, "Parent level disabled", "Accounts under a main group or group that is switched off."),
        (AccountStructure.DirectUnderControl, "Directly under a control", "Direct accounts under a control are not allowed."),
        (AccountStructure.LevelMissing, "Required level missing", "Every enabled level is required above an account."),
        (AccountStructure.KindMismatch, "Kind differs from the control", "Accounts, party accounts included, under a control of another kind."),
    ], ct);

    private async Task<IReadOnlyList<AuditCheck>> AuditAsync(bool postable, (string Kind, string Title, string Description)[] checks, CancellationToken ct)
    {
        var structure = await AccountControlStore.StructureAsync(db, ct);
        var issues = structure.Nodes.Where(n => n.IsPostable == postable).OrderBy(n => n.Code, StringComparer.Ordinal)
            .SelectMany(n => structure.IssuesOf(n.Id)).ToLookup(i => i.Kind);
        return checks.Select(c => new AuditCheck(c.Kind, c.Title, c.Description, issues[c.Kind].Select(i =>
        {
            var n = structure[i.NodeId];
            return new AuditRow(n.Id, n.Code, n.Name, structure.PathOf(n.Id), structure.PlaceOf(n.Id).Role, i.Message);
        }).ToList())).ToList();
    }

    /// <summary>Change History: the latest 500 changes to the chart and to Account Control, newest first.</summary>
    public async Task<IReadOnlyList<ChangeHistoryItem>> HistoryAsync(CancellationToken ct = default) =>
        await (from a in db.AuditLogs.AsNoTracking()
               where a.EntityType == "AccountNode" || a.EntityType == EntityType
               orderby a.At descending
               join u in db.Users on a.UserId equals u.Id into users
               from u in users.DefaultIfEmpty()
               select new ChangeHistoryItem(a.Id, a.At, a.Action, a.EntityId, u != null ? u.FullName : null, a.ChangesJson))
            .Take(500).ToListAsync(ct);

    public async Task<MigrationPreview> PreviewAsync(MigrationTarget target, CancellationToken ct = default)
    {
        Validate(target);
        var all = await db.AccountNodes.AsNoTracking().ToListAsync(ct);
        var plan = await PlanAsync(all, target, ct);
        var at = clock.UtcNow;
        return ToPreview(plan, target, Token(all, target, at), at);
    }

    public Task<MigrationPreview> ApplyAsync(ApplyMigrationCommand command, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var target = command.Target;
        Validate(target);
        await AccountsLock.AcquireAsync(db, TenantId, "chart", ct);
        var all = await db.AccountNodes.ToListAsync(ct);
        var parts = command.Token.Split(':');
        if (parts.Length != 2 || !long.TryParse(parts[1], out var unix)) throw Stale();
        var generatedAt = DateTimeOffset.FromUnixTimeSeconds(unix);
        if (clock.UtcNow - generatedAt > PreviewLifetime || Token(all, target, generatedAt) != command.Token) throw Stale();
        var plan = await PlanAsync(all, target, ct);
        if (plan.Rows.Any(r => r.Blocked is not null) || plan.Removed.Any(r => r.Blocked is not null))
            throw new ProblemException(409, AccountsErrors.MigrationBlocked, "Some rows are blocked. Fix them (rename, unmap) and preview again.");

        var byId = all.ToDictionary(n => n.Id);
        var changed = plan.Rows.Select(r => byId[r.Id]).ToList();
        // Codes are unique: park the changing nodes on temporary codes first.
        foreach (var n in changed) n.Code = "~" + n.Id.ToString("N");
        await db.SaveChangesAsync(ct);
        foreach (var r in plan.Rows)
        {
            var n = byId[r.Id];
            n.Code = r.NewCode;
            if (plan.NewParents.TryGetValue(r.Id, out var parentId))
            {
                var parent = byId[parentId];
                (n.ParentId, n.Level) = (parent.Id, parent.Level + 1);
                if (n.PartyId is null) n.Type = parent.Type;
            }
        }
        await db.SaveChangesAsync(ct);
        foreach (var level in plan.Removed.Select(r => byId[r.Id]).GroupBy(n => n.Level).OrderByDescending(g => g.Key))
        {
            db.AccountNodes.RemoveRange(level);
            await db.SaveChangesAsync(ct);
        }

        if (target.Mode == MigrationMode.Levels)
        {
            var s = await db.AccountControlSettings.FirstOrDefaultAsync(ct);
            if (s is null) db.AccountControlSettings.Add(s = new AccountControlSettings { TenantId = TenantId });
            (s.UseMainGroup, s.UseGroup, s.MaxGroupDepth, s.UpdatedAt, s.UpdatedByUserId) = (target.UseMainGroup, target.UseGroup, target.MaxGroupDepth, clock.UtcNow, ActorId);
            await db.SaveChangesAsync(ct);
        }
        await audit.WriteAsync(new AuditEntry(target.Mode == MigrationMode.Levels ? AuditActions.AccountStructureMigrated : AuditActions.AccountsRecoded,
            TenantId, ActorId, EntityType, TenantId, new { target, changed = plan.Rows.Count, removedGroups = plan.Removed.Select(r => r.Name) }), ct);
        return ToPreview(plan, target, command.Token, generatedAt);
    }, ct);

    private sealed record Plan(List<MigrationRow> Rows, List<MigrationRow> Removed, Dictionary<Guid, Guid> NewParents);

    private async Task<Plan> PlanAsync(IReadOnlyList<AccountNode> all, MigrationTarget target, CancellationToken ct) =>
        target.Mode == MigrationMode.Recode ? RecodePlan(all) : await LevelPlanAsync(all, target, ct);

    /// <summary>
    /// Accounts deeper than the target levels move up to the deepest group they may sit in (the control when main
    /// groups and groups are off); the emptied groups are removed. Ids, parties and the ledger stay.
    /// </summary>
    private async Task<Plan> LevelPlanAsync(IReadOnlyList<AccountNode> all, MigrationTarget target, CancellationToken ct)
    {
        var settings = await AccountControlStore.LoadAsync(db, ct);
        var goal = new AccountControlSettings { UseMainGroup = target.UseMainGroup, UseGroup = target.UseGroup, MaxGroupDepth = target.MaxGroupDepth };
        var structure = new AccountStructure(all.Select(NodeShape.Of), goal);
        var allowed = AccountStructure.AllowedDepth(goal);
        var byId = all.ToDictionary(n => n.Id);
        var mapped = (await db.AccountMappings.AsNoTracking().Select(m => m.AccountId).ToListAsync(ct)).ToHashSet();
        var salePersonControls = settings.SalePersonControls.ToHashSet();

        var removed = all.Where(n => !n.IsPostable && structure.PlaceOf(n.Id) is { ControlId: not null, Depth: var d } && d > allowed)
            .OrderBy(n => n.Code, StringComparer.Ordinal).ToList();
        var removedIds = removed.Select(n => n.Id).ToHashSet();
        var codes = new ChartCodes(all.ToList());
        var names = new Dictionary<Guid, HashSet<string>>();
        HashSet<string> NamesAt(Guid parentId) => names.TryGetValue(parentId, out var set) ? set : names[parentId] =
            all.Where(n => n.ParentId == parentId && !removedIds.Contains(n.Id)).Select(n => n.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var rows = new List<MigrationRow>();
        var newParents = new Dictionary<Guid, Guid>();
        foreach (var n in all.Where(n => n.IsPostable && removedIds.Contains(n.ParentId!.Value)).OrderBy(n => n.Code, StringComparer.Ordinal))
        {
            var place = structure.PlaceOf(n.Id);
            var chain = structure.GroupChain(n.Id);
            var parent = byId[allowed == 0 ? place.ControlId!.Value : chain[allowed - 1].Id];
            string? blocked = null;
            if (n.PartyId is not null && parent.Type != n.Type) blocked = $"A {n.Type} party cannot go under {parent.Name} ({parent.Type}).";
            else if (!NamesAt(parent.Id).Add(n.Name)) blocked = $"{parent.Name} already has an account named {n.Name}.";
            var code = blocked is null ? codes.Next(parent, true) : n.Code;
            rows.Add(new MigrationRow(n.Id, n.Name, true, n.Code, code, FromControl(structure, n.ParentId!.Value), FromControl(structure, parent.Id), blocked));
            newParents[n.Id] = parent.Id;
        }
        var removedRows = removed.Select(g => new MigrationRow(g.Id, g.Name, false, g.Code, "", FromControl(structure, g.ParentId!.Value), "",
            mapped.Contains(g.Id) ? "Postings use this group (Account mappings). Point the mapping elsewhere first."
            : g.IsSystem ? "A standard group cannot be removed."
            : salePersonControls.Contains(g.Id) ? "It is a sale person control." : null)).ToList();
        return new Plan(rows, removedRows, newParents);
    }

    /// <summary>Renumbers every code in tree order (groups 01, 02…; accounts 0001, 0002…), closing the gaps left by moves and deletes.</summary>
    private static Plan RecodePlan(IReadOnlyList<AccountNode> all)
    {
        var children = all.ToLookup(n => n.ParentId);
        var byId = all.ToDictionary(n => n.Id);
        var rows = new List<MigrationRow>();
        void Visit(AccountNode parent, string code)
        {
            var kids = children[parent.Id].OrderBy(n => n.Code, StringComparer.Ordinal).ToList();
            var (groups, accounts) = (0, 0);
            foreach (var n in kids)
            {
                var next = n.IsPostable ? $"{code}-{++accounts:0000}" : $"{code}-{++groups:00}";
                if (next != n.Code)
                    rows.Add(new MigrationRow(n.Id, n.Name, n.IsPostable, n.Code, next, byId[parent.Id].Name, byId[parent.Id].Name, null));
                Visit(n, next);
            }
        }
        foreach (var root in children[null]) Visit(root, root.Code);
        return new Plan(rows, [], []);
    }

    private static string FromControl(AccountStructure structure, Guid id)
    {
        var parts = new List<string>();
        for (Guid? p = id; p is { } pid && structure.Contains(pid); p = structure[pid].ParentId)
        {
            parts.Insert(0, structure[pid].Name);
            if (structure.PlaceOf(pid).Depth <= 0) break;
        }
        return string.Join(" › ", parts);
    }

    private static MigrationPreview ToPreview(Plan plan, MigrationTarget target, string token, DateTimeOffset at) => new(
        target, token, at, at + PreviewLifetime, plan.Rows, plan.Removed, plan.Rows.Count + plan.Removed.Count,
        plan.Rows.Count(r => r.Blocked is not null) + plan.Removed.Count(r => r.Blocked is not null));

    /// <summary>Ties a preview to the chart as it was and to the target, so apply refuses if anything changed.</summary>
    private static string Token(IEnumerable<AccountNode> all, MigrationTarget target, DateTimeOffset at)
    {
        var text = new StringBuilder($"{target.Mode}|{target.UseMainGroup}|{target.UseGroup}|{target.MaxGroupDepth}|{at.ToUnixTimeSeconds()}\n");
        foreach (var n in all.OrderBy(n => n.Id)) text.Append($"{n.Id}|{n.ParentId}|{n.Code}|{n.Name}|{n.IsPostable}|{n.IsControl}|{n.Type}\n");
        return $"{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())))}:{at.ToUnixTimeSeconds()}";
    }

    private static void Validate(MigrationTarget t)
    {
        if (t.MaxGroupDepth is < 1 or > AccountControlSettings.MaxGroupDepthLimit)
            throw ProblemException.BadRequest(AccountsErrors.AccountControlInvalid, $"Group depth is 1 to {AccountControlSettings.MaxGroupDepthLimit}.");
    }

    private static ProblemException Stale() =>
        new(409, AccountsErrors.MigrationStale, "The preview has expired or the chart changed since. Preview again.");

    private static object Snapshot(AccountControlSettings s) => new
    {
        s.IsActive, s.UseMainGroup, s.UseGroup, s.MaxGroupDepth, s.RequireAllEnabledLevels, s.AllowDirectAccountUnderControl, s.UseAccountClass,
        s.ShowExtraDetails, s.UseCountry, s.UseCurrency, s.SalePersonLabel, s.MultiSalePerson, s.SalePersonControlIds, s.DayBookPrintBalance,
    };
}

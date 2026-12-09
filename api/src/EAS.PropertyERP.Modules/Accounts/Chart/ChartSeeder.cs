using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Accounts.Chart;

/// <summary>
/// Adds the template nodes and mappings a tenant does not have yet (by SystemKey), so it is safe to run again and
/// later template additions reach existing tenants. Never renames or moves what is already there.
/// </summary>
public sealed class ChartSeeder(AppDbContext db, ITenantContext tenant, IClock clock)
{
    public Task SeedAsync(Guid actorUserId, CancellationToken ct) => db.InTransactionAsync(async () =>
    {
        await AccountsLock.AcquireAsync(db, tenant.TenantId ?? throw new TenantContextMissingException(), "chart", ct);
        var nodes = await db.AccountNodes.ToListAsync(ct);
        var byKey = nodes.Where(n => n.SystemKey is not null).ToDictionary(n => n.SystemKey!);
        var codes = new ChartCodes(nodes);

        foreach (var (nature, root) in ChartTemplate.Roots) Add(root, null, nature);
        await db.SaveChangesAsync(ct);

        var mapped = (await db.AccountMappings.Select(m => m.Key).ToListAsync(ct)).ToHashSet();
        foreach (var key in AccountMappingKeys.All.Where(k => !mapped.Contains(k.Key)))
            db.AccountMappings.Add(new AccountMapping { Key = key.Key, AccountId = byKey[key.DefaultNode].Id });
        await db.SaveChangesAsync(ct);

        // Module 04: a branch without a default cash account starts with Main cash.
        foreach (var branch in await db.Branches.Where(b => b.DefaultCashAccountId == null).ToListAsync(ct))
            branch.DefaultCashAccountId = byKey["CASH_MAIN"].Id;
        await db.SaveChangesAsync(ct);

        void Add(TemplateNode t, AccountNode? parent, AccountNature nature)
        {
            if (!byKey.TryGetValue(t.Key, out var node))
            {
                var taken = nodes.Where(n => n.ParentId == parent?.Id).Select(n => n.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                node = new AccountNode
                {
                    Id = Uuid.New(), ParentId = parent?.Id, Level = (parent?.Level ?? 0) + 1,
                    Code = parent is null ? ((int)nature).ToString() : codes.Next(parent, t.IsAccount),
                    Name = taken.Contains(t.Name) ? $"{t.Name} (standard)" : t.Name, NameUr = t.NameUr, Nature = nature, Type = t.Type,
                    IsPostable = t.IsAccount, IsSystem = true, SystemKey = t.Key, CreatedAt = clock.UtcNow, CreatedByUserId = actorUserId,
                    // The template's level-4 groups are the heads accounts are filed under: controls.
                    IsControl = !t.IsAccount && parent?.Level == 3, BalanceType = !t.IsAccount && parent?.Level == 3 ? AccountHeadTypes.BalanceTypeOf(t.Type) : default,
                };
                db.AccountNodes.Add(node);
                nodes.Add(node);
                byKey[t.Key] = node;
            }
            foreach (var child in t.Children) Add(child, node, nature);
        }
    }, ct);
}

/// <summary>
/// Hands out flex codes, eas-accounts style: digits only, the parent's code plus the child's own three digits
/// (Assets 1 · 1001 · 1001001 · 1001001001 · 1001001001007). Groups and accounts under one parent share one
/// sequence, so every code has the same width at its level and a code's prefix is always its parent.
/// </summary>
internal sealed class ChartCodes
{
    /// <summary>Digits of a node's own part of the code (roots are the one-digit nature).</summary>
    public const int Width = 3;
    private const int Max = 999;

    private readonly Dictionary<Guid, int> last = [];

    public ChartCodes(IEnumerable<AccountNode> nodes)
    {
        foreach (var n in nodes.Where(n => n.ParentId is not null)) Remember(n.ParentId!.Value, n.Code);
    }

    public string Next(AccountNode parent, bool account = false)
    {
        var number = last.GetValueOrDefault(parent.Id) + 1;
        if (number > Max)
            throw new ProblemException(409, AccountsErrors.AccountCodesFull,
                $"{parent.Name} already holds {Max} groups and accounts. Add a group under it and file the new ones there.");
        last[parent.Id] = number;
        return parent.Code + number.ToString(new string('0', Width));
    }

    private void Remember(Guid parent, string code)
    {
        if (code.Length <= Width || !int.TryParse(code[^Width..], out var number)) return;
        if (number > last.GetValueOrDefault(parent)) last[parent] = number;
    }
}

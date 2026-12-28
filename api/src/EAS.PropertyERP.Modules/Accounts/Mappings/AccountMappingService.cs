using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Accounts.Mappings;

public sealed record AccountMappingItem(string Key, string Label, string Group, bool IsHead, Guid? AccountId, string? AccountCode, string? AccountName);

/// <summary>Which account each automatic posting uses. Modules call <see cref="ResolveAsync"/>; nothing is hard-coded.</summary>
public sealed class AccountMappingService(AppDbContext db, ITenantContext tenant, IAuditLogger audit, Chart.ChartSeeder chart)
{
    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();

    public async Task<IReadOnlyList<AccountMappingItem>> ListAsync(CancellationToken ct = default)
    {
        var rows = await (
                from m in db.AccountMappings.AsNoTracking()
                join a in db.AccountNodes on new { m.TenantId, m.AccountId } equals new { a.TenantId, AccountId = a.Id }
                select new { m.Key, a.Id, a.Code, a.Name })
            .ToDictionaryAsync(x => x.Key, ct);
        return AccountMappingKeys.All.Select(k =>
        {
            var row = rows.GetValueOrDefault(k.Key);
            return new AccountMappingItem(k.Key, k.Label, k.Group, k.IsHead, row?.Id, row?.Code, row?.Name);
        }).ToList();
    }

    /// <summary>The mapped node, ready to post to (or to create accounts under, for a head).</summary>
    public async Task<AccountNode> ResolveAsync(string key, CancellationToken ct = default)
    {
        var definition = AccountMappingKeys.Find(key) ?? throw new InvalidOperationException($"Unknown mapping key {key}.");
        var mapped = Mapped(key);
        var account = await mapped.FirstOrDefaultAsync(ct);
        // A key added to the template after the company's chart was made: top the chart up once (adds only what is missing).
        if (account is null && !await db.AccountMappings.AnyAsync(m => m.Key == key, ct))
        {
            await chart.SeedAsync(tenant.UserId ?? Guid.Empty, ct);
            account = await mapped.FirstOrDefaultAsync(ct);
        }
        return account
               ?? throw ProblemException.BadRequest(AccountsErrors.MappingMissing, $"Choose an account for \"{definition.Label}\" in Account mappings.");
    }

    private IQueryable<AccountNode> Mapped(string key) =>
        from m in db.AccountMappings
        join a in db.AccountNodes on new { m.TenantId, m.AccountId } equals new { a.TenantId, AccountId = a.Id }
        where m.Key == key
        select a;

    public async Task SetAsync(string key, Guid accountId, CancellationToken ct = default)
    {
        var definition = AccountMappingKeys.Find(key) ?? throw ProblemException.NotFound(AccountsErrors.MappingUnknown, "Unknown mapping.");
        var account = await db.AccountNodes.AsNoTracking().FirstOrDefaultAsync(a => a.Id == accountId, ct);
        if (account is null || !account.IsActive || account.IsPostable == definition.IsHead || (definition.IsHead && account.Level < AccountNode.MinPostableLevel - 1))
            throw ProblemException.BadRequest(AccountsErrors.MappingInvalid, definition.IsHead ? "Choose an active group." : "Choose an active account.");
        var standard = await db.AccountNodes.AsNoTracking().Where(a => a.SystemKey == definition.DefaultNode)
            .Select(a => new { a.Nature, a.Type }).FirstOrDefaultAsync(ct);
        if (standard is not null && account.Nature != standard.Nature)
            throw ProblemException.BadRequest(AccountsErrors.MappingInvalid, $"\"{definition.Label}\" needs an account of category {standard.Nature}.");
        // A head decides what new accounts are: new customers must land under a customers head.
        if (standard is not null && definition.IsHead && account.Type != standard.Type)
            throw ProblemException.BadRequest(AccountsErrors.MappingInvalid, $"\"{definition.Label}\" needs a head of kind {standard.Type}.");

        var row = await db.AccountMappings.FirstOrDefaultAsync(m => m.Key == key, ct);
        var before = row?.AccountId;
        if (row is null) db.AccountMappings.Add(new AccountMapping { Key = key, AccountId = accountId });
        else row.AccountId = accountId;
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.AccountMappingChanged, TenantId, tenant.UserId, "AccountMapping", accountId,
            new { key, before, after = accountId, account.Code, account.Name }), ct);
    }
}

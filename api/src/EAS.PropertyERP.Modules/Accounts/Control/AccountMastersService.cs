using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Accounts.Control;

public enum AccountMasterKind
{
    /// <summary>The company's account types (Knitting, Weaving…).</summary>
    Classes,
    Countries,
    Currencies,
}

/// <summary>The small lists the sub account form picks from, with quick add: account types, countries, currencies.</summary>
public sealed class AccountMastersService(AppDbContext db, ITenantContext tenant, IAuditLogger audit)
{
    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid ActorId => tenant.UserId ?? Guid.Empty;

    public async Task<IReadOnlyList<AccountMasterItem>> ListAsync(AccountMasterKind kind, CancellationToken ct = default)
    {
        var used = kind switch
        {
            AccountMasterKind.Classes => await db.AccountNodes.AsNoTracking().Where(n => n.ClassId != null).GroupBy(n => n.ClassId!.Value).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct),
            AccountMasterKind.Countries => await db.AccountNodes.AsNoTracking().Where(n => n.CountryId != null).GroupBy(n => n.CountryId!.Value).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct),
            _ => await db.AccountNodes.AsNoTracking().Where(n => n.CurrencyId != null).GroupBy(n => n.CurrencyId!.Value).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct),
        };
        IEnumerable<AccountMasterItem> items = kind switch
        {
            AccountMasterKind.Classes => (await db.AccountClasses.AsNoTracking().ToListAsync(ct)).Select(x => new AccountMasterItem(x.Id, x.Name, x.NameUr, null, null, x.IsActive, used.GetValueOrDefault(x.Id))),
            AccountMasterKind.Countries => (await db.Countries.AsNoTracking().ToListAsync(ct)).Select(x => new AccountMasterItem(x.Id, x.Name, null, x.Code, null, x.IsActive, used.GetValueOrDefault(x.Id))),
            _ => (await db.Currencies.AsNoTracking().ToListAsync(ct)).Select(x => new AccountMasterItem(x.Id, x.Name, null, x.Code, x.RatePkr, x.IsActive, used.GetValueOrDefault(x.Id))),
        };
        return items.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task<AccountMasterItem> GetAsync(AccountMasterKind kind, Guid id, CancellationToken ct = default) =>
        (await ListAsync(kind, ct)).FirstOrDefault(x => x.Id == id) ?? throw NotFound();

    public async Task<Guid> CreateAsync(AccountMasterKind kind, SaveAccountMasterCommand c, CancellationToken ct = default)
    {
        var (name, code) = Validate(kind, c);
        await EnsureFreeAsync(kind, name, code, null, ct);
        var id = Uuid.New();
        switch (kind)
        {
            case AccountMasterKind.Classes: db.AccountClasses.Add(new AccountClass { Id = id, Name = name, NameUr = Clean(c.NameUr), IsActive = c.IsActive }); break;
            case AccountMasterKind.Countries: db.Countries.Add(new Country { Id = id, Name = name, Code = code, IsActive = c.IsActive }); break;
            default: db.Currencies.Add(new Currency { Id = id, Name = name, Code = code!, RatePkr = c.RatePkr ?? 0, IsActive = c.IsActive }); break;
        }
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.AccountMasterChanged, TenantId, ActorId, kind.ToString(), id, new { created = c }), ct);
        return id;
    }

    public async Task UpdateAsync(AccountMasterKind kind, Guid id, SaveAccountMasterCommand c, CancellationToken ct = default)
    {
        var (name, code) = Validate(kind, c);
        await EnsureFreeAsync(kind, name, code, id, ct);
        switch (kind)
        {
            case AccountMasterKind.Classes:
                var cls = await db.AccountClasses.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NotFound();
                (cls.Name, cls.NameUr, cls.IsActive) = (name, Clean(c.NameUr), c.IsActive);
                break;
            case AccountMasterKind.Countries:
                var country = await db.Countries.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NotFound();
                (country.Name, country.Code, country.IsActive) = (name, code, c.IsActive);
                break;
            default:
                var currency = await db.Currencies.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NotFound();
                (currency.Name, currency.Code, currency.RatePkr, currency.IsActive) = (name, code!, c.RatePkr ?? 0, c.IsActive);
                break;
        }
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.AccountMasterChanged, TenantId, ActorId, kind.ToString(), id, new { updated = c }), ct);
    }

    public async Task DeleteAsync(AccountMasterKind kind, Guid id, CancellationToken ct = default)
    {
        var inUse = kind switch
        {
            AccountMasterKind.Classes => await db.AccountNodes.AnyAsync(n => n.ClassId == id, ct),
            AccountMasterKind.Countries => await db.AccountNodes.AnyAsync(n => n.CountryId == id, ct),
            _ => await db.AccountNodes.AnyAsync(n => n.CurrencyId == id, ct),
        };
        if (inUse) throw new ProblemException(409, AccountsErrors.MasterInUse, "Accounts use it. Mark it inactive instead.");
        switch (kind)
        {
            case AccountMasterKind.Classes: db.AccountClasses.Remove(await db.AccountClasses.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NotFound()); break;
            case AccountMasterKind.Countries: db.Countries.Remove(await db.Countries.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NotFound()); break;
            default: db.Currencies.Remove(await db.Currencies.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NotFound()); break;
        }
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.AccountMasterChanged, TenantId, ActorId, kind.ToString(), id, new { deleted = true }), ct);
    }

    private static (string Name, string? Code) Validate(AccountMasterKind kind, SaveAccountMasterCommand c)
    {
        static ProblemException Invalid(string message) => ProblemException.BadRequest(AccountsErrors.AccountDetailsInvalid, message);
        var name = c.Name.Trim();
        if (name.Length is 0 or > 100) throw Invalid("Enter a name of up to 100 characters.");
        var code = Clean(c.Code)?.ToUpperInvariant();
        if (code?.Length > 3) throw Invalid("The code is up to 3 letters (PK, USD).");
        if (kind == AccountMasterKind.Currencies)
        {
            if (code is null) throw Invalid("Enter the currency code (USD, AED…).");
            if (c.RatePkr is null or < 0) throw Invalid("Enter the current rate in PKR.");
        }
        return (name, code);
    }

    private async Task EnsureFreeAsync(AccountMasterKind kind, string name, string? code, Guid? exceptId, CancellationToken ct)
    {
        var taken = kind switch
        {
            AccountMasterKind.Classes => await db.AccountClasses.AnyAsync(x => x.Name == name && x.Id != exceptId, ct),
            AccountMasterKind.Countries => await db.Countries.AnyAsync(x => x.Name == name && x.Id != exceptId, ct),
            _ => await db.Currencies.AnyAsync(x => (x.Code == code || x.Name == name) && x.Id != exceptId, ct),
        };
        if (taken) throw new ProblemException(409, AccountsErrors.MasterNameTaken, "One with this name or code already exists.");
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static ProblemException NotFound() => ProblemException.NotFound(AccountsErrors.MasterNotFound, "Not found.");
}

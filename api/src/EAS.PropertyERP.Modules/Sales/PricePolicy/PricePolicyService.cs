using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Sales;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Sales.PricePolicy;

public sealed record PricePolicyVersionItem(Guid Id, Guid PartyId, int VersionNo, DateOnly EffectiveDate, string? Remarks, int ItemCount);

public sealed record PricePolicyRateItem(Guid ProductId, string Sku, string Name, string BaseUnitCode, decimal Rate);

public sealed record PricePolicyDetail(Guid Id, Guid PartyId, int VersionNo, DateOnly EffectiveDate, string? Remarks, IReadOnlyList<PricePolicyRateItem> Rates);

public sealed record SavePricePolicyRate(Guid ProductId, decimal Rate);

public sealed record SavePricePolicyCommand(Guid PartyId, DateOnly EffectiveDate, string? Remarks, IReadOnlyList<SavePricePolicyRate> Rates);

/// <summary>The version in force for a customer on a date; null version = no policy (the price list rules).</summary>
public sealed record PricePolicyLookup(int? VersionNo, DateOnly? EffectiveDate, bool AllowManualRate, IReadOnlyDictionary<Guid, decimal> Rates);

/// <summary>Customer price policies: dated versions of item rates, read by the sale form and checked on save.</summary>
public sealed class PricePolicyService(AppDbContext db, ITenantContext tenant, IAuditLogger audit, IClock clock)
{
    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();

    public async Task<IReadOnlyList<PricePolicyVersionItem>> ListAsync(Guid partyId, CancellationToken ct = default) =>
        await db.PricePolicyVersions.AsNoTracking().Where(v => v.PartyId == partyId).OrderByDescending(v => v.EffectiveDate)
            .Select(v => new PricePolicyVersionItem(v.Id, v.PartyId, v.VersionNo, v.EffectiveDate, v.Remarks, v.Rates.Count)).ToListAsync(ct);

    public async Task<PricePolicyDetail> GetAsync(Guid id, CancellationToken ct = default)
    {
        var v = await db.PricePolicyVersions.AsNoTracking().Include(x => x.Rates).FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw ProblemException.NotFound(SalesErrors.NotFound, "Price policy version not found.");
        var ids = v.Rates.Select(r => r.ProductId).ToList();
        var products = await (from p in db.Products.AsNoTracking()
                              join u in db.MeasureUnits.AsNoTracking() on p.BaseUnitId equals u.Id
                              where ids.Contains(p.Id)
                              select new { p.Id, p.Sku, p.Name, u.Code }).ToDictionaryAsync(x => x.Id, ct);
        return new PricePolicyDetail(v.Id, v.PartyId, v.VersionNo, v.EffectiveDate, v.Remarks, v.Rates
            .Where(r => products.ContainsKey(r.ProductId))
            .Select(r => { var p = products[r.ProductId]; return new PricePolicyRateItem(r.ProductId, p.Sku, p.Name, p.Code, r.Rate); })
            .OrderBy(r => r.Name).ToList());
    }

    public Task<Guid> CreateAsync(SavePricePolicyCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        await CheckAsync(c, null, ct);
        var no = (await db.PricePolicyVersions.Where(v => v.PartyId == c.PartyId).MaxAsync(v => (int?)v.VersionNo, ct) ?? 0) + 1;
        var v = new PricePolicyVersion
        {
            Id = Uuid.New(), TenantId = TenantId, PartyId = c.PartyId, VersionNo = no, EffectiveDate = c.EffectiveDate, Remarks = Clean(c.Remarks),
            CreatedAt = clock.UtcNow, CreatedByUserId = tenant.UserId ?? Guid.Empty,
        };
        v.Rates.AddRange(c.Rates.Select(r => new PricePolicyRate { TenantId = TenantId, VersionId = v.Id, ProductId = r.ProductId, Rate = Math.Round(r.Rate, 4) }));
        db.PricePolicyVersions.Add(v);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.PricePolicySaved, TenantId, tenant.UserId ?? Guid.Empty, "PricePolicyVersion", v.Id,
            new { c.PartyId, v.VersionNo, c.EffectiveDate, items = c.Rates.Count }), ct);
        return v.Id;
    }, ct);

    public Task UpdateAsync(Guid id, SavePricePolicyCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var v = await db.PricePolicyVersions.Include(x => x.Rates).FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw ProblemException.NotFound(SalesErrors.NotFound, "Price policy version not found.");
        if (v.PartyId != c.PartyId) throw Invalid("A version stays with its customer.");
        await CheckAsync(c, id, ct);
        (v.EffectiveDate, v.Remarks) = (c.EffectiveDate, Clean(c.Remarks));
        db.PricePolicyRates.RemoveRange(v.Rates);
        await db.SaveChangesAsync(ct);
        db.PricePolicyRates.AddRange(c.Rates.Select(r => new PricePolicyRate { TenantId = TenantId, VersionId = v.Id, ProductId = r.ProductId, Rate = Math.Round(r.Rate, 4) }));
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.PricePolicySaved, TenantId, tenant.UserId ?? Guid.Empty, "PricePolicyVersion", v.Id,
            new { c.PartyId, v.VersionNo, c.EffectiveDate, items = c.Rates.Count }), ct);
        return 0;
    }, ct);

    /// <summary>Invoices keep the rates they were made with, so a version can go.</summary>
    public Task DeleteAsync(Guid id, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var v = await db.PricePolicyVersions.FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw ProblemException.NotFound(SalesErrors.NotFound, "Price policy version not found.");
        db.PricePolicyVersions.Remove(v);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.PricePolicyDeleted, TenantId, tenant.UserId ?? Guid.Empty, "PricePolicyVersion", v.Id,
            new { v.PartyId, v.VersionNo }), ct);
        return 0;
    }, ct);

    public async Task<PricePolicyLookup> LookupAsync(Guid partyId, DateOnly date, CancellationToken ct = default)
    {
        var allowManual = await db.SalesSettings.AsNoTracking().Select(s => (bool?)s.PolicyAllowManualRate).FirstOrDefaultAsync(ct) ?? true;
        var v = await db.PricePolicyVersions.AsNoTracking().Include(x => x.Rates)
            .Where(x => x.PartyId == partyId && x.EffectiveDate <= date).OrderByDescending(x => x.EffectiveDate).FirstOrDefaultAsync(ct);
        return v is null
            ? new PricePolicyLookup(null, null, allowManual, new Dictionary<Guid, decimal>())
            : new PricePolicyLookup(v.VersionNo, v.EffectiveDate, allowManual, v.Rates.ToDictionary(r => r.ProductId, r => r.Rate));
    }

    private async Task CheckAsync(SavePricePolicyCommand c, Guid? self, CancellationToken ct)
    {
        var party = await db.Parties.AsNoTracking().FirstOrDefaultAsync(p => p.Id == c.PartyId, ct) ?? throw Invalid("Choose the customer from the list.");
        if ((party.Roles & PartyRoles.Customer) == 0) throw Invalid($"{party.Name} is not a customer.");
        if (c.Remarks?.Trim().Length > 200) throw Invalid("Remarks are at most 200 characters.");
        if (c.Rates.Count == 0) throw Invalid("Add at least one item and its rate.");
        if (c.Rates.Count > 5000) throw Invalid("A version has at most 5000 items.");
        if (c.Rates.GroupBy(r => r.ProductId).Any(g => g.Count() > 1)) throw Invalid("Each item once in a version.");
        if (c.Rates.Any(r => r.Rate < 0 || r.Rate > 1_000_000_000m)) throw Invalid("A rate is 0 or more.");
        var ids = c.Rates.Select(r => r.ProductId).Distinct().ToList();
        if (await db.Products.CountAsync(p => ids.Contains(p.Id), ct) != ids.Count) throw Invalid("Choose the items from this company's products.");
        if (await db.PricePolicyVersions.AnyAsync(v => v.PartyId == c.PartyId && v.EffectiveDate == c.EffectiveDate && v.Id != self, ct))
            throw new ProblemException(409, SalesErrors.Invalid, "This customer already has a version from that date.");
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static ProblemException Invalid(string message) => ProblemException.BadRequest(SalesErrors.Invalid, message);
}

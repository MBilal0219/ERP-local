using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Accounts.Tax;

public sealed record TaxRateItem(Guid Id, decimal Percent, DateOnly EffectiveFrom, string? Notes, DateTimeOffset CreatedAt);

/// <param name="CurrentPercent">The rate for today; null when tax is off or no rate starts on or before today.</param>
public sealed record TaxSettingsItem(bool Enabled, decimal? CurrentPercent, IReadOnlyList<TaxRateItem> Rates);

public sealed record AddTaxRateCommand(decimal Percent, DateOnly EffectiveFrom, string? Notes);

/// <summary>
/// Sales tax: on or off for the company, and its rate by date. A rate is never edited: a change is a new rate from a
/// date, so every old rate stays on record. Sales and purchases copy the rate onto each line when they are saved.
/// </summary>
public sealed class TaxService(AppDbContext db, ITenantContext tenant, IAuditLogger audit, IClock clock)
{
    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid ActorId => tenant.UserId ?? Guid.Empty;

    public async Task<TaxSettingsItem> GetAsync(CancellationToken ct = default)
    {
        var enabled = await db.TaxSettings.AsNoTracking().Select(s => s.Enabled).FirstOrDefaultAsync(ct);
        var rates = await db.TaxRates.AsNoTracking().OrderByDescending(r => r.EffectiveFrom)
            .Select(r => new TaxRateItem(r.Id, r.Percent, r.EffectiveFrom, r.Notes, r.CreatedAt)).ToListAsync(ct);
        var today = BusinessDate.Of(clock.UtcNow);
        var current = enabled ? rates.FirstOrDefault(r => r.EffectiveFrom <= today)?.Percent : null;
        return new TaxSettingsItem(enabled, current, rates);
    }

    public Task<TaxSettingsItem> SetEnabledAsync(bool enabled, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var s = await db.TaxSettings.FirstOrDefaultAsync(ct);
        if (s is null) db.TaxSettings.Add(s = new TaxSettings { TenantId = TenantId });   // the key is the tenant: set it, or EF makes one up
        (s.Enabled, s.UpdatedAt, s.UpdatedByUserId) = (enabled, clock.UtcNow, ActorId);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.TaxSettingsChanged, TenantId, ActorId, "TaxSettings", TenantId, new { enabled }), ct);
        return await GetAsync(ct);
    }, ct);

    public Task<TaxSettingsItem> AddRateAsync(AddTaxRateCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        if (c.Percent is < 0 or > 100) throw Invalid("The rate must be between 0 and 100.");
        if (await db.TaxRates.AnyAsync(r => r.EffectiveFrom == c.EffectiveFrom, ct))
            throw Invalid($"A rate already starts on {c.EffectiveFrom:dd MMM yyyy}. Pick another date, or remove that rate first.");
        var rate = new TaxRate
        {
            Id = Uuid.New(), Percent = Math.Round(c.Percent, 4), EffectiveFrom = c.EffectiveFrom, Notes = string.IsNullOrWhiteSpace(c.Notes) ? null : c.Notes.Trim(),
            CreatedAt = clock.UtcNow, CreatedByUserId = ActorId,
        };
        db.TaxRates.Add(rate);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.TaxRateAdded, TenantId, ActorId, "TaxRate", rate.Id, new { rate.Percent, rate.EffectiveFrom, rate.Notes }), ct);
        return await GetAsync(ct);
    }, ct);

    /// <summary>Documents keep the rate they were saved with, so removing a rate changes no saved document.</summary>
    public Task<TaxSettingsItem> DeleteRateAsync(Guid id, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var rate = await db.TaxRates.FirstOrDefaultAsync(r => r.Id == id, ct)
                   ?? throw ProblemException.NotFound(AccountsErrors.TaxRateNotFound, "Tax rate not found.");
        db.TaxRates.Remove(rate);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.TaxRateDeleted, TenantId, ActorId, "TaxRate", rate.Id, new { rate.Percent, rate.EffectiveFrom }), ct);
        return await GetAsync(ct);
    }, ct);

    /// <summary>The company's rate on a date; null when tax is off (then no line is taxed, whatever its product says).</summary>
    public async Task<decimal?> RateOnAsync(DateOnly date, CancellationToken ct = default)
    {
        if (!await db.TaxSettings.AnyAsync(s => s.Enabled, ct)) return null;
        return await db.TaxRates.Where(r => r.EffectiveFrom <= date).OrderByDescending(r => r.EffectiveFrom)
            .Select(r => (decimal?)r.Percent).FirstOrDefaultAsync(ct) ?? 0;
    }

    /// <summary>A line's rate: none when tax is off, else the product's own rate, else the company's.</summary>
    public static decimal PercentFor(decimal? companyRate, decimal? productPercent) => companyRate is null ? 0 : productPercent ?? companyRate.Value;

    /// <summary>Each line's tax: its rate on its amount less its share of the bill discount, to the paisa.</summary>
    public static IReadOnlyList<decimal> LineTaxes(IReadOnlyList<(decimal Amount, decimal Percent)> lines, decimal billDiscount)
    {
        var subtotal = lines.Sum(l => l.Amount);
        return lines.Select(l =>
        {
            var taxable = subtotal == 0 ? 0 : l.Amount - billDiscount * l.Amount / subtotal;
            return Math.Round(taxable * l.Percent / 100, 2, MidpointRounding.AwayFromZero);
        }).ToList();
    }

    private static ProblemException Invalid(string message) => ProblemException.BadRequest(AccountsErrors.TaxInvalid, message);
}

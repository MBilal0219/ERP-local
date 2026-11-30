using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Accounts.Fiscal;

public sealed record FiscalPeriodItem(Guid Id, DateOnly StartDate, DateOnly EndDate, FiscalPeriodStatus Status);
public sealed record FiscalYearItem(Guid Id, string Name, DateOnly StartDate, DateOnly EndDate, FiscalYearStatus Status, int Vouchers, IReadOnlyList<FiscalPeriodItem> Periods);

/// <summary>
/// Financial years (July–June by default) with twelve monthly periods. A locked period takes postings only from holders
/// of Periods.PostToLocked; a closed year takes none. Profit of past years needs no closing voucher: the balance sheet
/// shows it as retained earnings.
/// </summary>
public sealed class FiscalService(AppDbContext db, ITenantContext tenant, IPermissionService permissions, IAuditLogger audit, IClock clock)
{
    private const int FirstMonth = 7;

    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();

    public async Task<IReadOnlyList<FiscalYearItem>> ListAsync(CancellationToken ct = default)
    {
        var years = await db.FiscalYears.AsNoTracking().OrderByDescending(y => y.StartDate).ToListAsync(ct);
        var periods = await db.FiscalPeriods.AsNoTracking().OrderBy(p => p.StartDate).ToListAsync(ct);
        var counts = await db.JournalEntries.GroupBy(e => e.FiscalYearId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        return years.Select(y => new FiscalYearItem(y.Id, y.Name, y.StartDate, y.EndDate, y.Status, counts.GetValueOrDefault(y.Id),
            periods.Where(p => p.FiscalYearId == y.Id).Select(p => new FiscalPeriodItem(p.Id, p.StartDate, p.EndDate, p.Status)).ToList())).ToList();
    }

    public async Task EnsureCurrentYearAsync(CancellationToken ct)
    {
        var today = BusinessDate.Of(clock.UtcNow);
        if (await db.FiscalYears.AnyAsync(y => y.StartDate <= today && y.EndDate >= today, ct)) return;
        Add(YearStart(today));
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Adds the year after the last one, or the one before the first (for old entries). No gaps are possible.</summary>
    public Task<Guid> CreateAsync(bool previous, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        await AccountsLock.AcquireAsync(db, TenantId, "fiscal", ct);
        var years = await db.FiscalYears.OrderBy(y => y.StartDate).ToListAsync(ct);
        var start = years.Count == 0 ? YearStart(BusinessDate.Of(clock.UtcNow))
            : previous ? years[0].StartDate.AddYears(-1) : years[^1].EndDate.AddDays(1);
        var year = Add(start);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.FiscalYearCreated, TenantId, tenant.UserId, "FiscalYear", year.Id, new { year.Name }), ct);
        return year.Id;
    }, ct);

    public async Task SetPeriodAsync(Guid periodId, bool locked, CancellationToken ct = default)
    {
        var period = await db.FiscalPeriods.FirstOrDefaultAsync(p => p.Id == periodId, ct)
            ?? throw ProblemException.NotFound(AccountsErrors.FiscalYearNotFound, "Period not found.");
        if (await db.FiscalYears.AnyAsync(y => y.Id == period.FiscalYearId && y.Status == FiscalYearStatus.Closed, ct)) throw Closed();
        var status = locked ? FiscalPeriodStatus.Locked : FiscalPeriodStatus.Open;
        if (period.Status == status) return;
        period.Status = status;
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(locked ? AuditActions.FiscalPeriodLocked : AuditActions.FiscalPeriodUnlocked, TenantId, tenant.UserId,
            "FiscalPeriod", periodId, new { period.StartDate, period.EndDate }), ct);
    }

    public async Task SetYearAsync(Guid yearId, bool closed, CancellationToken ct = default)
    {
        var year = await db.FiscalYears.FirstOrDefaultAsync(y => y.Id == yearId, ct)
            ?? throw ProblemException.NotFound(AccountsErrors.FiscalYearNotFound, "Financial year not found.");
        var status = closed ? FiscalYearStatus.Closed : FiscalYearStatus.Open;
        if (year.Status == status) return;
        year.Status = status;
        if (closed)
        {
            foreach (var p in await db.FiscalPeriods.Where(p => p.FiscalYearId == yearId).ToListAsync(ct)) p.Status = FiscalPeriodStatus.Locked;
        }
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(closed ? AuditActions.FiscalYearClosed : AuditActions.FiscalYearReopened, TenantId, tenant.UserId,
            "FiscalYear", yearId, new { year.Name }), ct);
    }

    /// <summary>The year a date belongs to, refusing closed years and (without the right) locked periods.</summary>
    internal async Task<FiscalYear> EnsureOpenAsync(DateOnly date, CancellationToken ct)
    {
        var year = await db.FiscalYears.AsNoTracking().FirstOrDefaultAsync(y => y.StartDate <= date && y.EndDate >= date, ct)
            ?? throw ProblemException.BadRequest(AccountsErrors.FiscalYearNotFound, "No financial year covers this date. Add it in Financial years.");
        if (year.Status == FiscalYearStatus.Closed) throw Closed();
        var locked = await db.FiscalPeriods.AnyAsync(p => p.StartDate <= date && p.EndDate >= date && p.Status == FiscalPeriodStatus.Locked, ct);
        if (locked && !await permissions.HasAsync(TenantId, tenant.UserId ?? Guid.Empty, Permissions.Periods.PostToLocked, ct))
            throw new ProblemException(409, AccountsErrors.PeriodLocked, "This month is locked. Choose a later date or ask for it to be unlocked.");
        return year;
    }

    private FiscalYear Add(DateOnly start)
    {
        var end = start.AddYears(1).AddDays(-1);
        var year = new FiscalYear { Id = Uuid.New(), Name = $"{start.Year}-{end.Year % 100:00}", StartDate = start, EndDate = end };
        db.FiscalYears.Add(year);
        for (var m = start; m <= end; m = m.AddMonths(1))
            db.FiscalPeriods.Add(new FiscalPeriod { Id = Uuid.New(), FiscalYearId = year.Id, StartDate = m, EndDate = m.AddMonths(1).AddDays(-1) });
        return year;
    }

    private static DateOnly YearStart(DateOnly day) => new(day.Month >= FirstMonth ? day.Year : day.Year - 1, FirstMonth, 1);
    private static ProblemException Closed() => new(409, AccountsErrors.FiscalYearClosed, "This financial year is closed.");
}

using System.Text.RegularExpressions;
using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts;
using EAS.PropertyERP.Modules.Company.Branches;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Company.Series;

/// <summary>
/// The one numbering engine of every module (eas-accounts' series setup, with its reset and per-branch rules actually honoured).
/// <see cref="NextAsync"/> takes a number inside the caller's transaction under a lock, so numbers have no gaps and no
/// duplicates; <see cref="PeekAsync"/> only shows the next one. No active series = an error, never a typed-in number.
/// A document type with no series at all gets its default (vouchers: CRV-{FY}-00001, carrying on from the old counters).
/// </summary>
public sealed partial class SeriesService(
    AppDbContext db, ITenantContext tenant, ITenantModules modules, IBranchScope branches, IAuditLogger audit, IClock clock)
{
    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid ActorId => tenant.UserId ?? Guid.Empty;

    public async Task<SeriesSetup> ListAsync(CancellationToken ct = default)
    {
        var types = await TypesAsync(ct);
        await EnsureDefaultsAsync(types, ct);
        var codes = types.Select(t => t.Code).ToList();
        var rows = await db.DocumentSeries.AsNoTracking().Where(s => codes.Contains(s.DocumentType)).ToListAsync(ct);
        var items = await ProjectAsync(rows, ct);
        var today = BusinessDate.Of(clock.UtcNow);
        var fy = await db.FiscalYears.AsNoTracking().FirstOrDefaultAsync(y => y.StartDate <= today && y.EndDate >= today, ct);
        return new SeriesSetup(
            types.Select(t => new DocumentTypeItem(t.Code, t.Name, t.Module)).ToList(),
            items.OrderBy(i => codes.IndexOf(i.DocumentType)).ThenBy(i => i.BranchName ?? "").ThenByDescending(i => i.IsActive).ToList(),
            fy is null ? null : FyCode(fy.StartDate, fy.EndDate));
    }

    public async Task<SeriesItem> GetAsync(Guid id, CancellationToken ct = default)
    {
        var row = await db.DocumentSeries.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct) ?? throw NotFound();
        return (await ProjectAsync([row], ct))[0];
    }

    public Task<Guid> CreateAsync(SaveSeriesCommand command, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var series = new DocumentSeries { Id = Uuid.New(), DocumentType = command.DocumentType.Trim().ToUpperInvariant(), CreatedAt = clock.UtcNow, CreatedByUserId = ActorId };
        await ApplyAsync(series, command, used: false, ct);
        db.DocumentSeries.Add(series);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.SeriesCreated, TenantId, ActorId, "DocumentSeries", series.Id, Snapshot(series)), ct);
        return series.Id;
    }, ct);

    public Task UpdateAsync(Guid id, SaveSeriesCommand command, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var series = await db.DocumentSeries.FirstOrDefaultAsync(s => s.Id == id, ct) ?? throw NotFound();
        await AccountsLock.AcquireAsync(db, TenantId, $"series:{id:N}", ct);   // not while a number is being taken
        if (!string.Equals(command.DocumentType.Trim(), series.DocumentType, StringComparison.OrdinalIgnoreCase))
            throw ProblemException.BadRequest(CompanyErrors.SeriesInvalid, "The document type of a series cannot change. Add a new series instead.");
        var before = Snapshot(series);
        await ApplyAsync(series, command, await UsedAsync(id, ct), ct);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.SeriesUpdated, TenantId, ActorId, "DocumentSeries", id, new { before, after = Snapshot(series) }), ct);
    }, ct);

    public Task DeleteAsync(Guid id, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var series = await db.DocumentSeries.FirstOrDefaultAsync(s => s.Id == id, ct) ?? throw NotFound();
        await AccountsLock.AcquireAsync(db, TenantId, $"series:{id:N}", ct);
        if (await UsedAsync(id, ct))
            throw new ProblemException(409, CompanyErrors.SeriesInUse, "Documents already carry numbers from this series. Turn it off instead.");
        db.DocumentSeries.Remove(series);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.SeriesDeleted, TenantId, ActorId, "DocumentSeries", id, Snapshot(series)), ct);
    }, ct);

    /// <summary>The number the next document of this type would get (nothing is reserved).</summary>
    public async Task<SeriesPreview> PeekAsync(string documentType, Guid? branchId, DateOnly date, CancellationToken ct = default)
    {
        var branch = await branches.ResolveForWriteAsync(branchId, ct);
        var series = await ResolveAsync(documentType, branch, ct);
        var (key, fy) = await PeriodAsync(series, date, ct);
        var last = await db.DocumentSeriesCounters.AsNoTracking()
            .Where(c => c.SeriesId == series.Id && c.PeriodKey == key).Select(c => (int?)c.LastNumber).FirstOrDefaultAsync(ct) ?? 0;
        return new SeriesPreview(Format(series, last + 1, date, fy), series.Name);
    }

    /// <summary>Takes the next number. Must run inside the transaction that saves the document: the counter stays locked until commit.</summary>
    public Task<SeriesNumber> NextAsync(string documentType, Guid branchId, DateOnly date, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var series = await ResolveAsync(documentType, branchId, ct);
        await AccountsLock.AcquireAsync(db, TenantId, $"series:{series.Id:N}", ct);
        var (key, fy) = await PeriodAsync(series, date, ct);
        var counter = await db.DocumentSeriesCounters.FirstOrDefaultAsync(c => c.SeriesId == series.Id && c.PeriodKey == key, ct);
        if (counter is null) db.DocumentSeriesCounters.Add(counter = new DocumentSeriesCounter { SeriesId = series.Id, PeriodKey = key });
        else await db.Entry(counter).ReloadAsync(ct);
        var number = ++counter.LastNumber;
        return new SeriesNumber(series.Id, number, Format(series, number, date, fy));
    }, ct);

    /// <summary>The branch's own active series, else the one for every branch.</summary>
    private async Task<DocumentSeries> ResolveAsync(string documentType, Guid branchId, CancellationToken ct)
    {
        var type = DocumentTypes.Find(documentType) ?? throw ProblemException.BadRequest(CompanyErrors.SeriesInvalid, $"\"{documentType}\" has no numbering.");
        var series = await FindActiveAsync(type.Code, branchId, ct);
        if (series is null && !await db.DocumentSeries.AnyAsync(s => s.DocumentType == type.Code, ct))
        {
            await EnsureDefaultsAsync([type], ct);
            series = await FindActiveAsync(type.Code, branchId, ct);
        }
        return series ?? throw new ProblemException(409, CompanyErrors.SeriesMissing,
            $"{type.Name} has no active numbering series for this branch. Turn one on in Settings → Document numbering.");
    }

    private Task<DocumentSeries?> FindActiveAsync(string type, Guid branchId, CancellationToken ct) =>
        db.DocumentSeries.AsNoTracking().Where(s => s.DocumentType == type && s.IsActive && (s.BranchId == branchId || s.BranchId == null))
            .OrderBy(s => s.BranchId == null).FirstOrDefaultAsync(ct);

    /// <summary>
    /// A type that never had a series gets its default one (for every branch). Voucher types carry on from the counters
    /// they used before the series engine, so the next voucher number does not start again from 1.
    /// </summary>
    private Task EnsureDefaultsAsync(IReadOnlyList<DocumentTypeInfo> types, CancellationToken ct) => db.InTransactionAsync(async () =>
    {
        var codes = types.Select(t => t.Code).ToList();
        var existing = await db.DocumentSeries.AsNoTracking().Where(s => codes.Contains(s.DocumentType)).Select(s => s.DocumentType).Distinct().ToListAsync(ct);
        var missing = types.Where(t => !existing.Contains(t.Code)).ToList();
        if (missing.Count == 0) return;

        await AccountsLock.AcquireAsync(db, TenantId, "series-defaults", ct);
        existing = await db.DocumentSeries.AsNoTracking().Where(s => codes.Contains(s.DocumentType)).Select(s => s.DocumentType).Distinct().ToListAsync(ct);
        missing = missing.Where(t => !existing.Contains(t.Code)).ToList();
        if (missing.Count == 0) return;

        var missingCodes = missing.Select(t => t.Code).ToList();
        var legacy = await (from s in db.VoucherSequences.AsNoTracking()
                            join y in db.FiscalYears.AsNoTracking() on s.FiscalYearId equals y.Id
                            where missingCodes.Contains(s.VoucherType)
                            select new { s.VoucherType, y.StartDate, y.EndDate, s.LastNumber }).ToListAsync(ct);
        foreach (var type in missing)
        {
            var series = new DocumentSeries
            {
                Id = Uuid.New(), DocumentType = type.Code, Name = type.Name, Prefix = type.DefaultPrefix, Digits = 5, Reset = type.DefaultReset,
                CreatedAt = clock.UtcNow, CreatedByUserId = ActorId,
            };
            db.DocumentSeries.Add(series);
            foreach (var l in legacy.Where(l => l.VoucherType == type.Code))
                db.DocumentSeriesCounters.Add(new DocumentSeriesCounter { SeriesId = series.Id, PeriodKey = FyCode(l.StartDate, l.EndDate), LastNumber = l.LastNumber });
        }
        await db.SaveChangesAsync(ct);
    }, ct);

    private async Task ApplyAsync(DocumentSeries series, SaveSeriesCommand c, bool used, CancellationToken ct)
    {
        var type = DocumentTypes.Find(series.DocumentType) ?? throw Invalid("Choose a document type.");
        if (!(await TypesAsync(ct)).Contains(type)) throw Invalid($"{type.Name} belongs to a module that is switched off.");
        var prefix = (c.Prefix ?? "").Trim();
        var suffix = string.IsNullOrWhiteSpace(c.Suffix) ? null : c.Suffix.Trim();
        var pattern = prefix + suffix;
        if (pattern.Length == 0) throw Invalid("Enter a prefix or a suffix, so numbers of different documents cannot clash.");
        if (!Allowed().IsMatch(pattern)) throw Invalid("Use letters, digits, - / _ . and the tokens {FY}, {YYYY}, {YY}, {MM}.");
        if (c.Digits is < 3 or > 8) throw Invalid("Digits are 3 to 8.");
        if (c.Reset == SeriesReset.FiscalYear && !pattern.Contains("{FY}"))
            throw Invalid("A series that starts again every financial year needs {FY} in its prefix or suffix.");
        if (c.Reset == SeriesReset.Month && !(pattern.Contains("{MM}") && (pattern.Contains("{FY}") || pattern.Contains("{YY"))))
            throw Invalid("A series that starts again every month needs {MM} and a year ({FY}, {YYYY} or {YY}).");
        if (used && c.Reset != series.Reset)
            throw Invalid("Numbers are already taken from this series, so its reset cannot change. Add a new series instead.");
        if (c.BranchId is { } b && !await db.Branches.AnyAsync(x => x.Id == b, ct))
            throw ProblemException.BadRequest(CompanyErrors.BranchNotFound, "Branch not found.");
        if (await db.DocumentSeries.AnyAsync(s => s.Id != series.Id && s.Prefix == prefix && s.Suffix == suffix, ct))
            throw new ProblemException(409, CompanyErrors.SeriesPrefixTaken, "Another series already uses this prefix and suffix; their numbers would clash.");
        if (c.IsActive && await db.DocumentSeries.AnyAsync(s => s.Id != series.Id && s.IsActive && s.DocumentType == series.DocumentType && s.BranchId == c.BranchId, ct))
            throw new ProblemException(409, CompanyErrors.SeriesActiveExists,
                $"{type.Name} already has an active series for {(c.BranchId is null ? "every branch" : "this branch")}. Turn that one off first.");

        series.BranchId = c.BranchId;
        series.Name = c.Name.Trim();
        series.Prefix = prefix;
        series.Suffix = suffix;
        series.Digits = c.Digits;
        series.Reset = c.Reset;
        series.IsActive = c.IsActive;
        series.Remarks = string.IsNullOrWhiteSpace(c.Remarks) ? null : c.Remarks.Trim();
    }

    private async Task<(string Key, FiscalYear? Year)> PeriodAsync(DocumentSeries series, DateOnly date, CancellationToken ct)
    {
        FiscalYear? year = null;
        if (series.Reset == SeriesReset.FiscalYear || (series.Prefix + series.Suffix).Contains("{FY}"))
            year = await db.FiscalYears.AsNoTracking().FirstOrDefaultAsync(y => y.StartDate <= date && y.EndDate >= date, ct)
                ?? throw ProblemException.BadRequest(CompanyErrors.SeriesInvalid, $"No financial year covers {date:dd-MMM-yyyy}.");
        var key = series.Reset switch
        {
            SeriesReset.FiscalYear => FyCode(year!.StartDate, year.EndDate),
            SeriesReset.Month => date.ToString("yyyyMM"),
            _ => "",
        };
        return (key, year);
    }

    private static string Format(DocumentSeries s, int number, DateOnly date, FiscalYear? fy) =>
        Fill(s.Prefix, date, fy) + number.ToString().PadLeft(s.Digits, '0') + Fill(s.Suffix ?? "", date, fy);

    private static string Fill(string text, DateOnly date, FiscalYear? fy) => text
        .Replace("{FY}", fy is null ? "" : FyCode(fy.StartDate, fy.EndDate))
        .Replace("{YYYY}", date.Year.ToString("0000"))
        .Replace("{YY}", (date.Year % 100).ToString("00"))
        .Replace("{MM}", date.Month.ToString("00"));

    private static string FyCode(DateOnly start, DateOnly end) => $"{start.Year % 100:00}{end.Year % 100:00}";

    private async Task<IReadOnlyList<DocumentTypeInfo>> TypesAsync(CancellationToken ct)
    {
        var enabled = await modules.EnabledAsync(TenantId, ct);
        return DocumentTypes.All.Where(t => enabled.Contains(t.Module)).ToList();
    }

    private Task<bool> UsedAsync(Guid id, CancellationToken ct) => db.DocumentSeriesCounters.AnyAsync(c => c.SeriesId == id && c.LastNumber > 0, ct);

    private async Task<List<SeriesItem>> ProjectAsync(IReadOnlyList<DocumentSeries> rows, CancellationToken ct)
    {
        var ids = rows.Select(r => r.Id).ToList();
        var counters = await db.DocumentSeriesCounters.AsNoTracking().Where(c => ids.Contains(c.SeriesId)).ToListAsync(ct);
        var branchNames = await db.Branches.AsNoTracking().ToDictionaryAsync(b => b.Id, b => b.Name, ct);
        var today = BusinessDate.Of(clock.UtcNow);
        var fy = await db.FiscalYears.AsNoTracking().FirstOrDefaultAsync(y => y.StartDate <= today && y.EndDate >= today, ct);
        return rows.Select(s =>
        {
            var key = s.Reset switch
            {
                SeriesReset.FiscalYear => fy is null ? null : FyCode(fy.StartDate, fy.EndDate),
                SeriesReset.Month => today.ToString("yyyyMM"),
                _ => "",
            };
            var last = counters.FirstOrDefault(c => c.SeriesId == s.Id && c.PeriodKey == key)?.LastNumber ?? 0;
            return new SeriesItem(s.Id, s.BranchId, s.BranchId is { } b ? branchNames.GetValueOrDefault(b) : null, s.DocumentType,
                DocumentTypes.Find(s.DocumentType)?.Name ?? s.DocumentType, s.Name, s.Prefix, s.Suffix, s.Digits, s.Reset, s.IsActive, s.Remarks,
                counters.Any(c => c.SeriesId == s.Id && c.LastNumber > 0), Format(s, last + 1, today, fy));
        }).ToList();
    }

    private static object Snapshot(DocumentSeries s) => new { s.DocumentType, s.BranchId, s.Name, s.Prefix, s.Suffix, s.Digits, s.Reset, s.IsActive };

    [GeneratedRegex(@"^([A-Za-z0-9\-/_.]|\{FY\}|\{YYYY\}|\{YY\}|\{MM\})+$")]
    private static partial Regex Allowed();

    private static ProblemException Invalid(string message) => ProblemException.BadRequest(CompanyErrors.SeriesInvalid, message);
    private static ProblemException NotFound() => ProblemException.NotFound(CompanyErrors.SeriesNotFound, "Series not found.");
}

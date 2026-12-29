using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Printing;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts;
using EAS.PropertyERP.Modules.Printing.Reports;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Printing;

/// <summary>
/// The letterhead, the report library (module 01d report designer) and which report each document prints with. Every
/// company has the default reports (made the first time the library is opened, or drawn from the ready design until then).
/// </summary>
public sealed class PrintSettingsService(AppDbContext db, ITenantContext tenant, IAuditLogger audit, IClock clock)
{
    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid UserId => tenant.UserId ?? Guid.Empty;

    /// <summary>The documents that choose a report, and the data source each prints from.</summary>
    public static readonly IReadOnlyList<(PrintDocumentKind Kind, string Source, string Label)> Documents =
    [
        (PrintDocumentKind.SaleInvoice, ReportSources.SaleInvoice, "Sale invoice"), (PrintDocumentKind.Voucher, ReportSources.Voucher, "Voucher"),
        (PrintDocumentKind.PartyLedger, ReportSources.PartyLedger, "Party ledger"),
    ];

    // ---- Letterhead ----

    public async Task<LetterheadItem> GetLetterheadAsync(CancellationToken ct = default)
    {
        var company = await CompanyNameAsync(ct);
        var p = await db.CompanyProfiles.AsNoTracking()
            .Select(x => new { x.PrintName, x.NameUr, x.Tagline, x.Address, x.Phone, x.Email, x.Website, x.Ntn, x.Strn, x.BankDetails, HasLogo = x.Logo != null, x.LetterheadDesign, x.ListPaper })
            .FirstOrDefaultAsync(ct);
        return p is null
            ? new LetterheadItem(company, null, null, null, null, null, null, null, null, null, false, null, ReportStarters.Letterhead())
            : new LetterheadItem(company, p.PrintName, p.NameUr, p.Tagline, p.Address, p.Phone, p.Email, p.Website, p.Ntn, p.Strn, p.HasLogo,
                p.BankDetails, ReportRules.ReadLetterhead(p.LetterheadDesign), p.ListPaper);
    }

    public Task SaveLetterheadAsync(SaveLetterheadCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var v = CleanLetterhead(c);
        var design = c.Design is null ? null : ReportRules.ValidateLetterhead(c.Design);
        var p = await db.CompanyProfiles.FirstOrDefaultAsync(ct);
        if (p is null)
        {
            p = new CompanyProfile { TenantId = TenantId };
            db.CompanyProfiles.Add(p);
        }
        (p.PrintName, p.NameUr, p.Tagline, p.Address, p.Phone, p.Email, p.Website, p.Ntn, p.Strn, p.BankDetails) =
            (v.PrintName, v.NameUr, v.Tagline, v.Address, v.Phone, v.Email, v.Website, v.Ntn, v.Strn, v.BankDetails);
        if (design is not null) p.LetterheadDesign = ReportRules.Write(design);
        (p.LetterheadUpdatedAt, p.UpdatedByUserId) = (clock.UtcNow, tenant.UserId);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.LetterheadSaved, TenantId, UserId, "CompanyProfile", TenantId,
            new { v.PrintName, v.NameUr, v.Ntn, Design = design is not null, Watermark = design?.Watermark.Kind.ToString() }), ct);
    }, ct);

    /// <summary>The sheet list exports print on (Reports &amp; print). A4, A5 or B5 only: a receipt roll is no page for a table.</summary>
    public Task SaveListPaperAsync(SaveListPaperCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        if (c.Paper is not (PaperSize.A4 or PaperSize.A5 or PaperSize.B5)) throw ReportRules.Invalid("Lists export on A4, A5 or B5.");
        var p = await db.CompanyProfiles.FirstOrDefaultAsync(ct);
        if (p is null)
        {
            p = new CompanyProfile { TenantId = TenantId };
            db.CompanyProfiles.Add(p);
        }
        if (p.ListPaper == c.Paper) return;
        (p.ListPaper, p.UpdatedByUserId) = (c.Paper, tenant.UserId);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.LetterheadSaved, TenantId, UserId, "CompanyProfile", TenantId, new { ListPaper = c.Paper.ToString() }), ct);
    }, ct);

    /// <summary>Checks a letterhead's details (before saving, and the preview's unsaved ones): trimmed, empty = none.</summary>
    public static SaveLetterheadCommand CleanLetterhead(SaveLetterheadCommand c)
    {
        var v = new SaveLetterheadCommand(
            Clean(c.PrintName, 120, "Name on prints"), Clean(c.NameUr, 120, "Urdu name"), Clean(c.Tagline, 120, "Tagline"),
            Clean(c.Address, 250, "Address"), Clean(c.Phone, 80, "Phone"), Clean(c.Email, 120, "Email"), Clean(c.Website, 120, "Website"),
            Clean(c.Ntn, 30, "NTN"), Clean(c.Strn, 30, "STRN"), Clean(c.BankDetails, 300, "Bank details"));
        if (v.Email is not null && (!v.Email.Contains('@') || v.Email.Contains(' ')))
            throw Invalid("Enter a valid email address, or leave it empty.");
        return v;
    }

    // ---- Report library ----

    /// <summary>Every report of the company, the default ones first (made now if this company has never opened the library).</summary>
    public async Task<IReadOnlyList<ReportListItem>> ListReportsAsync(CancellationToken ct = default)
    {
        await EnsureDefaultsAsync(ct);
        var rows = await db.PrintReports.AsNoTracking().Select(r => new { r.Id, r.Name, r.Source, r.SystemKey, r.Design, r.UpdatedAt }).ToListAsync(ct);
        var used = await UsedByAsync(ct);
        return rows
            .Select(r => (r, pack: ReportRules.Read(r.Design), source: ReportSources.Get(r.Source)))
            .Where(x => x.pack is not null && x.source is not null)
            .OrderBy(x => x.r.SystemKey is null).ThenBy(x => x.r.Name)
            .Select(x => new ReportListItem(x.r.Id, x.r.Name, x.source!.Key, x.source.Label, x.source.ModuleLabel, x.r.SystemKey is not null,
                x.pack!.Templates.Select(Summary).ToList(), x.r.UpdatedAt, used.GetValueOrDefault(x.r.Id, [])))
            .ToList();
    }

    public static ReportTemplateSummary Summary(ReportTemplate t) => new(t.Id, t.Name, t.Paper, t.Orientation, t.Theme, t.Active, t.IsDefault, t.IsEmpty);

    public async Task<ReportItem> GetReportAsync(Guid id, CancellationToken ct = default)
    {
        var r = await db.PrintReports.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw ReportNotFound();
        var used = await UsedByAsync(ct);
        return new ReportItem(r.Id, r.Name, r.SystemKey is not null, ReportRules.Read(r.Design) ?? throw ReportNotFound(), r.UpdatedAt,
            used.GetValueOrDefault(r.Id, []));
    }

    public Task<Guid> CreateReportAsync(SaveReportCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var name = await CleanNameAsync(c.Name, null, ct);
        if (await db.PrintReports.CountAsync(ct) >= PrintReport.MaxPerCompany)
            throw Invalid($"A company keeps at most {PrintReport.MaxPerCompany} reports. Delete one you no longer use.");
        var design = ReportRules.Validate(c.Design);
        var now = clock.UtcNow;
        var r = new PrintReport
        {
            Id = Guid.NewGuid(), TenantId = TenantId, Name = name, Source = design.Source, Design = ReportRules.Write(design), CreatedAt = now,
            UpdatedAt = now, UpdatedByUserId = UserId,
        };
        db.PrintReports.Add(r);
        await db.SaveChangesAsync(ct);
        await Audit(AuditActions.PrintReportSaved, r, design, true, ct);
        return r.Id;
    }, ct);

    public Task SaveReportAsync(Guid id, SaveReportCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var r = await db.PrintReports.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw ReportNotFound();
        var name = await CleanNameAsync(c.Name, id, ct);
        var design = ReportRules.Validate(c.Design);
        if (design.Source != r.Source) throw Invalid("A saved report keeps its module. Make a new report for another module.");
        (r.Name, r.Design, r.UpdatedAt, r.UpdatedByUserId) = (name, ReportRules.Write(design), clock.UtcNow, UserId);
        await db.SaveChangesAsync(ct);
        await Audit(AuditActions.PrintReportSaved, r, design, false, ct);
    }, ct);

    /// <summary>Deletes a report of the company's own that no document is set to; the default reports stay.</summary>
    public Task DeleteReportAsync(Guid id, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var r = await db.PrintReports.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw ReportNotFound();
        if (r.SystemKey is not null)
            throw ProblemException.BadRequest(PrintErrors.ReportIsDefault, "This is a default report. Change it as you like, but it cannot be deleted.");
        if ((await UsedByAsync(ct)).TryGetValue(id, out var docs) && docs.Count > 0)
            throw ProblemException.BadRequest(PrintErrors.ReportInUse, $"{string.Join(" and ", docs)} print with this report. Choose another report there first.");
        db.PrintReports.Remove(r);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.PrintReportDeleted, TenantId, UserId, "PrintReport", id, new { r.Name, r.Source }), ct);
    }, ct);

    private Task Audit(string action, PrintReport r, ReportPack design, bool created, CancellationToken ct) =>
        audit.WriteAsync(new AuditEntry(action, TenantId, UserId, "PrintReport", r.Id,
            new { r.Name, r.Source, Created = created, Templates = design.Templates.Select(t => $"{t.Name} ({t.Paper}{(t.Active ? "" : ", off")})").ToList() }), ct);

    public static ReportMeta Meta() => new(ReportSources.All, ReportSources.Company, ReportFormat.DateFormats, ReportFormat.DefaultDate);

    /// <summary>The default reports this company does not have yet (a deleted name in the way gets a number).</summary>
    private async Task EnsureDefaultsAsync(CancellationToken ct)
    {
        var have = await db.PrintReports.AsNoTracking().Where(r => r.SystemKey != null).Select(r => r.SystemKey!).ToListAsync(ct);
        var missing = ReportStarters.Defaults.Where(d => !have.Contains(d.Source)).ToList();
        await RefreshUntouchedAsync(ct);
        if (missing.Count == 0) return;
        await db.InTransactionAsync(async () =>
        {
            var names = (await db.PrintReports.AsNoTracking().Select(r => r.Name.ToLower()).ToListAsync(ct)).ToHashSet();
            var now = clock.UtcNow;
            foreach (var (source, label) in missing)
            {
                var name = label;
                for (var i = 2; names.Contains(name.ToLower()); i++) name = $"{label} {i}";
                names.Add(name.ToLower());
                db.PrintReports.Add(new PrintReport
                {
                    Id = Guid.NewGuid(), TenantId = TenantId, Name = name, Source = source, SystemKey = source,
                    Design = ReportRules.Write(ReportStarters.Pack(source)), CreatedAt = now, UpdatedAt = now, UpdatedByUserId = UserId,
                });
            }
            await db.SaveChangesAsync(ct);
        }, ct);
    }

    /// <summary>A default report nobody has saved since it was made takes the current ready design (new elements reach it).</summary>
    private async Task RefreshUntouchedAsync(CancellationToken ct)
    {
        var rows = await db.PrintReports.Where(r => r.SystemKey != null && r.UpdatedAt == r.CreatedAt).ToListAsync(ct);
        var changed = false;
        foreach (var r in rows)
        {
            var design = ReportRules.Write(ReportStarters.Pack(r.SystemKey!));
            if (design == r.Design) continue;
            r.Design = design;   // UpdatedAt stays: the report is still untouched
            changed = true;
        }
        if (changed) await db.SaveChangesAsync(ct);
    }

    private async Task<Dictionary<Guid, IReadOnlyList<string>>> UsedByAsync(CancellationToken ct) =>
        (await db.PrintDocumentSettings.AsNoTracking().Where(s => s.ReportId != null).Select(s => new { s.ReportId, s.Kind }).ToListAsync(ct))
        .GroupBy(x => x.ReportId!.Value)
        .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(x => Documents.First(d => d.Kind == x.Kind).Label).ToList());

    private async Task<string> CleanNameAsync(string? value, Guid? self, CancellationToken ct)
    {
        var name = Clean(value, PrintReport.MaxName, "Report name") ?? throw Invalid("Give the report a name.");
        var lower = name.ToLower();
        if (await db.PrintReports.AnyAsync(t => t.Name.ToLower() == lower && t.Id != self, ct)) throw Invalid("A report with this name already exists.");
        return name;
    }

    // ---- Which report each document prints with ----

    public async Task<IReadOnlyList<ReportAssignment>> AssignmentsAsync(CancellationToken ct = default)
    {
        var rows = await db.PrintDocumentSettings.AsNoTracking().ToListAsync(ct);
        return Documents.Select(d => new ReportAssignment(d.Kind, d.Source, d.Label, rows.FirstOrDefault(r => r.Kind == d.Kind)?.ReportId)).ToList();
    }

    public Task SaveAssignmentAsync(PrintDocumentKind kind, SaveAssignmentCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var doc = Document(kind);
        if (c.ReportId is { } id)
        {
            var source = await db.PrintReports.Where(r => r.Id == id).Select(r => r.Source).FirstOrDefaultAsync(ct) ?? throw ReportNotFound();
            if (source != doc.Source) throw Invalid($"Choose a report made for {doc.Label.ToLower()}s.");
        }
        var row = await db.PrintDocumentSettings.FirstOrDefaultAsync(s => s.Kind == kind, ct);
        if (row is null)
        {
            row = new PrintDocumentSetting { Id = Guid.NewGuid(), TenantId = TenantId, Kind = kind };
            db.PrintDocumentSettings.Add(row);
        }
        (row.ReportId, row.UpdatedAt, row.UpdatedByUserId) = (c.ReportId, clock.UtcNow, UserId);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.PrintSettingsSaved, TenantId, UserId, "PrintDocumentSetting", row.Id,
            new { Kind = kind.ToString(), c.ReportId }), ct);
    }, ct);

    /// <summary>
    /// The report a document prints with: the one chosen in its settings, else the default report (the saved one, or the
    /// ready design when the company has not opened the library yet).
    /// </summary>
    public async Task<(Guid Id, string Name, ReportPack Pack)> ReportForAsync(PrintDocumentKind kind, CancellationToken ct = default)
    {
        var doc = Document(kind);
        var chosen = await db.PrintDocumentSettings.AsNoTracking().Where(s => s.Kind == kind).Select(s => s.ReportId).FirstOrDefaultAsync(ct);
        var row = chosen is { } id ? await db.PrintReports.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct) : null;
        row ??= await db.PrintReports.AsNoTracking().FirstOrDefaultAsync(r => r.SystemKey == doc.Source, ct);
        // An untouched default prints with the current ready design (see RefreshUntouchedAsync).
        var pack = row is null ? null : row.SystemKey is { } key && row.UpdatedAt == row.CreatedAt ? ReportStarters.Pack(key) : ReportRules.Read(row.Design);
        return pack is null ? (Guid.Empty, doc.Label, ReportStarters.Pack(doc.Source)) : (row!.Id, row.Name, pack);
    }

    public static (PrintDocumentKind Kind, string Source, string Label) Document(PrintDocumentKind kind) =>
        Documents.FirstOrDefault(d => d.Kind == kind) is { Source: not null } d
            ? d
            : throw ProblemException.NotFound(PrintErrors.UnknownDocument, "There is no such document to print.");

    private Task<string> CompanyNameAsync(CancellationToken ct) =>
        db.Tenants.AsNoTracking().Where(t => t.Id == TenantId).Select(t => t.Name).FirstAsync(ct);

    private static string? Clean(string? value, int max, string label)
    {
        var v = value?.Trim();
        if (string.IsNullOrEmpty(v)) return null;
        if (v.Length > max) throw Invalid($"{label} is at most {max} characters.");
        return v;
    }

    private static ProblemException ReportNotFound() => ProblemException.NotFound(PrintErrors.ReportNotFound, "This report was not found.");
    private static ProblemException Invalid(string message) => ProblemException.BadRequest(PrintErrors.Invalid, message);
}

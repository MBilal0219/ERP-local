using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Printing;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Printing;

/// <summary>
/// The letterhead and each document's print settings (module 01d). A document with nothing saved prints with its defaults.
/// </summary>
public sealed class PrintSettingsService(AppDbContext db, ITenantContext tenant, IAuditLogger audit, IClock clock)
{
    private const int MaxTitle = 60;
    private const int MaxSignature = 40;
    private const int MaxSignaturesText = 200;

    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();

    public static readonly IReadOnlyList<PrintDocumentKind> Kinds = [PrintDocumentKind.Voucher, PrintDocumentKind.SaleInvoice];

    public static string DefaultTitle(PrintDocumentKind kind) => kind switch
    {
        PrintDocumentKind.SaleInvoice => "Sales invoice",
        _ => "Voucher",
    };

    public static IReadOnlyList<string> DefaultSignatures(PrintDocumentKind kind) => kind switch
    {
        PrintDocumentKind.SaleInvoice => ["Received by", "Authorised signature"],
        _ => ["Prepared by", "Checked by", "Approved by"],
    };

    // ---- Letterhead ----

    public async Task<LetterheadItem> GetLetterheadAsync(CancellationToken ct = default)
    {
        var company = await CompanyNameAsync(ct);
        var p = await db.CompanyProfiles.AsNoTracking()
            .Select(x => new { x.PrintName, x.NameUr, x.Tagline, x.Address, x.Phone, x.Email, x.Website, x.Ntn, x.Strn, x.BankDetails, HasLogo = x.Logo != null })
            .FirstOrDefaultAsync(ct);
        return p is null
            ? new LetterheadItem(company, null, null, null, null, null, null, null, null, null, false)
            : new LetterheadItem(company, p.PrintName, p.NameUr, p.Tagline, p.Address, p.Phone, p.Email, p.Website, p.Ntn, p.Strn, p.HasLogo, p.BankDetails);
    }

    public Task SaveLetterheadAsync(SaveLetterheadCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var v = CleanLetterhead(c);
        var p = await db.CompanyProfiles.FirstOrDefaultAsync(ct);
        if (p is null)
        {
            p = new CompanyProfile { TenantId = TenantId };
            db.CompanyProfiles.Add(p);
        }
        (p.PrintName, p.NameUr, p.Tagline, p.Address, p.Phone, p.Email, p.Website, p.Ntn, p.Strn, p.BankDetails) =
            (v.PrintName, v.NameUr, v.Tagline, v.Address, v.Phone, v.Email, v.Website, v.Ntn, v.Strn, v.BankDetails);
        (p.LetterheadUpdatedAt, p.UpdatedByUserId) = (clock.UtcNow, tenant.UserId);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.LetterheadSaved, TenantId, tenant.UserId ?? Guid.Empty, "CompanyProfile", TenantId, v), ct);
    }, ct);

    /// <summary>Checks a letterhead (before saving, and the preview's unsaved one): trimmed, empty = none.</summary>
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

    // ---- Templates ----

    public async Task<IReadOnlyList<PrintTemplateListItem>> ListTemplatesAsync(CancellationToken ct = default)
    {
        var rows = await db.PrintTemplates.AsNoTracking().OrderBy(t => t.Name).Select(t => new { t.Id, t.Name, t.Design, t.UpdatedAt }).ToListAsync(ct);
        var used = await UsedByAsync(ct);
        return rows.Select(r =>
        {
            var d = PrintDesigns.Read(r.Design);
            return new PrintTemplateListItem(r.Id, r.Name, d.Preset, d.Color, r.UpdatedAt, used.GetValueOrDefault(r.Id, []));
        }).ToList();
    }

    public async Task<PrintTemplateItem> GetTemplateAsync(Guid id, CancellationToken ct = default)
    {
        var t = await db.PrintTemplates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw TemplateNotFound();
        var used = await UsedByAsync(ct);
        return new PrintTemplateItem(t.Id, t.Name, PrintDesigns.Read(t.Design), t.UpdatedAt, used.GetValueOrDefault(t.Id, []));
    }

    public Task<Guid> CreateTemplateAsync(CreatePrintTemplateCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var name = await CleanNameAsync(c.Name, null, ct);
        if (await db.PrintTemplates.CountAsync(ct) >= PrintTemplate.MaxPerCompany)
            throw Invalid($"A company keeps at most {PrintTemplate.MaxPerCompany} print templates. Delete one you no longer use.");
        PrintDesign design;
        if (c.CopyOf is { } from)
            design = PrintDesigns.Read((await db.PrintTemplates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == from, ct) ?? throw TemplateNotFound()).Design);
        else if (c.Preset is { } preset && Enum.IsDefined(preset)) design = PrintDesigns.Preset(preset);
        else design = PrintDesigns.Preset(DesignPreset.Blank);
        var now = clock.UtcNow;
        var t = new PrintTemplate
        {
            Id = Guid.NewGuid(), TenantId = TenantId, Name = name, Design = PrintDesigns.Write(design), CreatedAt = now, UpdatedAt = now,
            UpdatedByUserId = tenant.UserId ?? Guid.Empty,
        };
        db.PrintTemplates.Add(t);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.PrintTemplateSaved, TenantId, tenant.UserId ?? Guid.Empty, "PrintTemplate", t.Id,
            new { t.Name, From = c.CopyOf is null ? design.Preset.ToString() : "copy", Created = true }), ct);
        return t.Id;
    }, ct);

    public Task SaveTemplateAsync(Guid id, SavePrintTemplateCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var t = await db.PrintTemplates.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw TemplateNotFound();
        var name = await CleanNameAsync(c.Name, id, ct);
        var design = PrintDesigns.Validate(c.Design);
        (t.Name, t.Design, t.UpdatedAt, t.UpdatedByUserId) = (name, PrintDesigns.Write(design), clock.UtcNow, tenant.UserId ?? Guid.Empty);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.PrintTemplateSaved, TenantId, tenant.UserId ?? Guid.Empty, "PrintTemplate", t.Id,
            new { t.Name, Preset = design.Preset.ToString(), design.Color, Header = design.Header.ToString(), Elements = design.Elements.Count }), ct);
    }, ct);

    /// <summary>Deletes a template no document prints with (choose another template there first).</summary>
    public Task DeleteTemplateAsync(Guid id, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var t = await db.PrintTemplates.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw TemplateNotFound();
        if ((await UsedByAsync(ct)).TryGetValue(id, out var kinds) && kinds.Count > 0)
            throw ProblemException.BadRequest(PrintErrors.TemplateInUse,
                $"{string.Join(" and ", kinds.Select(k => KindLabel(k)))} print with this template. Choose another template there first.");
        db.PrintTemplates.Remove(t);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.PrintTemplateDeleted, TenantId, tenant.UserId ?? Guid.Empty, "PrintTemplate", id, new { t.Name }), ct);
    }, ct);

    /// <summary>What a document prints with: its template, or the built-in Classic design.</summary>
    public async Task<PrintDesign> DesignForAsync(PrintDocumentKind kind, CancellationToken ct = default) =>
        await DesignAsync(await db.PrintDocumentSettings.AsNoTracking().Where(s => s.Kind == kind).Select(s => s.TemplateId).FirstOrDefaultAsync(ct), ct);

    /// <summary>A template's design, or the built-in Classic design when none (or one since deleted) is given.</summary>
    public async Task<PrintDesign> DesignAsync(Guid? templateId, CancellationToken ct = default)
    {
        if (templateId is not { } id) return PrintDesigns.Default;
        return PrintDesigns.Read(await db.PrintTemplates.AsNoTracking().Where(t => t.Id == id).Select(t => t.Design).FirstOrDefaultAsync(ct));
    }

    public static string KindLabel(PrintDocumentKind kind) => kind == PrintDocumentKind.SaleInvoice ? "Sales invoices" : "Vouchers";

    private async Task<Dictionary<Guid, IReadOnlyList<PrintDocumentKind>>> UsedByAsync(CancellationToken ct) =>
        (await db.PrintDocumentSettings.AsNoTracking().Where(s => s.TemplateId != null).Select(s => new { s.TemplateId, s.Kind }).ToListAsync(ct))
        .GroupBy(x => x.TemplateId!.Value).ToDictionary(g => g.Key, g => (IReadOnlyList<PrintDocumentKind>)g.Select(x => x.Kind).ToList());

    private async Task<string> CleanNameAsync(string? value, Guid? self, CancellationToken ct)
    {
        var name = Clean(value, PrintTemplate.MaxName, "Template name") ?? throw Invalid("Give the template a name.");
        var lower = name.ToLower();
        if (await db.PrintTemplates.AnyAsync(t => t.Name.ToLower() == lower && t.Id != self, ct)) throw Invalid("A template with this name already exists.");
        return name;
    }

    private static ProblemException TemplateNotFound() => ProblemException.NotFound(PrintErrors.TemplateNotFound, "This print template was not found.");

    // ---- Document settings ----

    public async Task<IReadOnlyList<PrintSettingItem>> ListAsync(CancellationToken ct = default)
    {
        var rows = await db.PrintDocumentSettings.AsNoTracking().ToListAsync(ct);
        return Kinds.Select(k => ToItem(k, rows.FirstOrDefault(r => r.Kind == k))).ToList();
    }

    public async Task<PrintSettingItem> GetAsync(PrintDocumentKind kind, CancellationToken ct = default)
    {
        EnsureKind(kind);
        return ToItem(kind, await db.PrintDocumentSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Kind == kind, ct));
    }

    public Task SaveAsync(PrintDocumentKind kind, SavePrintSettingCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var o = Validate(kind, c);
        if (c.TemplateId is { } templateId && !await db.PrintTemplates.AnyAsync(t => t.Id == templateId, ct)) throw TemplateNotFound();
        var row = await db.PrintDocumentSettings.FirstOrDefaultAsync(s => s.Kind == kind, ct);
        if (row is null)
        {
            row = new PrintDocumentSetting { Id = Guid.NewGuid(), TenantId = TenantId, Kind = kind };
            db.PrintDocumentSettings.Add(row);
        }
        row.Paper = o.Paper;
        row.Title = o.Title == DefaultTitle(kind) ? null : o.Title;
        (row.ShowLogo, row.ShowUrdu, row.Terms, row.Footer, row.Copies) = (o.ShowLogo, o.ShowUrdu, o.Terms, o.Footer, o.Copies);
        row.Signatures = string.Join('|', o.Signatures);
        row.Layout = o.Doc == DocumentLayout.Default ? null : o.Doc.Write();
        row.TemplateId = c.TemplateId;
        (row.UpdatedAt, row.UpdatedByUserId) = (clock.UtcNow, tenant.UserId ?? Guid.Empty);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.PrintSettingsSaved, TenantId, tenant.UserId ?? Guid.Empty, "PrintDocumentSetting", row.Id,
            new { Kind = kind.ToString(), Paper = o.Paper.ToString(), o.Title, o.ShowLogo, o.ShowUrdu, o.Copies, Signatures = o.Signatures.Count }), ct);
    }, ct);

    /// <summary>The options a document prints with: what is saved, else its defaults.</summary>
    public async Task<PrintOptions> OptionsAsync(PrintDocumentKind kind, CancellationToken ct = default) => ToOptions(await GetAsync(kind, ct));

    /// <summary>Checks unsaved settings (the preview, and before saving) and resolves them to print options.</summary>
    public static PrintOptions Validate(PrintDocumentKind kind, SavePrintSettingCommand c)
    {
        EnsureKind(kind);
        if (!Enum.IsDefined(c.Paper)) throw Invalid("Choose a paper size.");
        if (c.Copies is < 1 or > 3) throw Invalid("Print 1 to 3 copies.");
        var title = Clean(c.Title, MaxTitle, "Title") ?? DefaultTitle(kind);
        var terms = Clean(c.Terms, PrintDocumentSetting.MaxTerms, "Terms");
        var footer = Clean(c.Footer, PrintDocumentSetting.MaxFooter, "Footer");
        var signatures = (c.Signatures ?? []).Select(s => s?.Trim().Replace("|", "/") ?? "").Where(s => s.Length > 0).ToList();
        if (signatures.Count > PrintDocumentSetting.MaxSignatures) throw Invalid($"Use at most {PrintDocumentSetting.MaxSignatures} signature lines.");
        if (signatures.Any(s => s.Length > MaxSignature)) throw Invalid($"A signature line is at most {MaxSignature} characters.");
        if (string.Join('|', signatures).Length > MaxSignaturesText) throw Invalid("The signature lines are too long.");
        return new PrintOptions(c.Paper, title, c.ShowLogo, c.ShowUrdu, terms, footer, signatures, c.Copies, DocumentLayout.Validate(c.Layout));
    }

    public static PrintOptions ToOptions(PrintSettingItem s) =>
        new(s.Paper, s.Title ?? s.DefaultTitle, s.ShowLogo, s.ShowUrdu, s.Terms, s.Footer, s.Signatures, s.Copies, s.Layout);

    private static PrintSettingItem ToItem(PrintDocumentKind kind, PrintDocumentSetting? r) => r is null
        ? new PrintSettingItem(kind, DefaultTitle(kind), PaperSize.A4, null, true, true, null, null, DefaultSignatures(kind), 1, false, DocumentLayout.Default)
        : new PrintSettingItem(kind, DefaultTitle(kind), r.Paper, r.Title, r.ShowLogo, r.ShowUrdu, r.Terms, r.Footer,
            string.IsNullOrEmpty(r.Signatures) ? [] : r.Signatures.Split('|'), r.Copies, true, DocumentLayout.Read(r.Layout), r.TemplateId);

    private Task<string> CompanyNameAsync(CancellationToken ct) =>
        db.Tenants.AsNoTracking().Where(t => t.Id == TenantId).Select(t => t.Name).FirstAsync(ct);

    private static void EnsureKind(PrintDocumentKind kind)
    {
        if (!Kinds.Contains(kind)) throw ProblemException.NotFound(PrintErrors.UnknownDocument, "There is no such document to print.");
    }

    private static string? Clean(string? value, int max, string label)
    {
        var v = value?.Trim();
        if (string.IsNullOrEmpty(v)) return null;
        if (v.Length > max) throw Invalid($"{label} is at most {max} characters.");
        return v;
    }

    private static ProblemException Invalid(string message) => ProblemException.BadRequest(PrintErrors.Invalid, message);
}

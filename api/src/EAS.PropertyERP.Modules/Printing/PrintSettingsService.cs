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

    // ---- Design ----

    /// <summary>The company's design (the Classic ready design when none is saved) and the ready designs to pick from.</summary>
    public async Task<PrintDesignItem> GetDesignAsync(CancellationToken ct = default)
    {
        var json = await db.CompanyProfiles.AsNoTracking().Select(x => x.PrintDesign).FirstOrDefaultAsync(ct);
        return new PrintDesignItem(PrintDesigns.Read(json), json is not null, PrintDesigns.Presets.Select(PrintDesigns.Preset).ToList());
    }

    /// <summary>What documents print with.</summary>
    public async Task<PrintDesign> DesignAsync(CancellationToken ct = default) =>
        PrintDesigns.Read(await db.CompanyProfiles.AsNoTracking().Select(x => x.PrintDesign).FirstOrDefaultAsync(ct));

    public Task SaveDesignAsync(PrintDesign design, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var d = PrintDesigns.Validate(design);
        var p = await db.CompanyProfiles.FirstOrDefaultAsync(ct);
        if (p is null)
        {
            p = new CompanyProfile { TenantId = TenantId };
            db.CompanyProfiles.Add(p);
        }
        p.PrintDesign = PrintDesigns.Write(d);
        (p.LetterheadUpdatedAt, p.UpdatedByUserId) = (clock.UtcNow, tenant.UserId);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.PrintDesignSaved, TenantId, tenant.UserId ?? Guid.Empty, "CompanyProfile", TenantId,
            new { Preset = d.Preset.ToString(), d.Color, Header = d.Header.ToString(), Elements = d.Elements.Count }), ct);
    }, ct);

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
            string.IsNullOrEmpty(r.Signatures) ? [] : r.Signatures.Split('|'), r.Copies, true, DocumentLayout.Read(r.Layout));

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

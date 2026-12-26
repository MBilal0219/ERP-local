using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Printing;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts.Reports;
using EAS.PropertyERP.Modules.Accounts.Vouchers;
using EAS.PropertyERP.Modules.Printing.Reports;
using EAS.PropertyERP.Modules.Products.Barcodes;
using EAS.PropertyERP.Modules.Products.Items;
using System.Text.Json;
using EAS.PropertyERP.Modules.Sales;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Printing;

/// <summary>
/// Prints documents and reports (module 01d): the document's data + the report chosen for it = HTML the browser prints, or a
/// PDF from the same HTML. Documents are read through their own services, so a user prints only what they may open.
/// </summary>
public sealed class PrintService(
    AppDbContext db, ITenantContext tenant, PrintSettingsService settings, CompanyLogoService logos, VoucherService vouchers, SaleService sales,
    LedgerService ledger, ProductService products, BarcodeService barcodes, IPdfRenderer pdf, IClock clock)
{
    /// <summary>Where the browser loads the Urdu font from (the app's own wwwroot).</summary>
    public const string BrowserAssetBase = "/";

    // ---- Documents ----

    public async Task<PrintedDocument> SaleAsync(Guid id, PrintRequest r, bool forPdf, CancellationToken ct = default)
    {
        var s = await sales.GetAsync(id, ct);
        var data = ReportSources.FromSale(await StartAsync(s.BranchId, ct), s);
        return await DrawAsync(PrintDocumentKind.SaleInvoice, data, r.TemplateId, r.Values, forPdf, s.InvoiceNo ?? $"draft-{s.Id:N}"[..14], ct);
    }

    public async Task<PrintedDocument> VoucherAsync(Guid id, PrintRequest r, bool forPdf, CancellationToken ct = default)
    {
        var v = await vouchers.PrintAsync(id, ct);
        var data = ReportSources.FromVoucher(await StartAsync(v.Voucher.BranchId, ct), v);
        return await DrawAsync(PrintDocumentKind.Voucher, data, r.TemplateId, r.Values, forPdf, v.Voucher.VoucherNo, ct);
    }

    public async Task<PrintedDocument> LedgerAsync(LedgerPrintRequest r, bool forPdf, CancellationToken ct = default)
    {
        if (r.To < r.From) throw ReportRules.Invalid("The end date is before the start date.");
        var view = await ledger.GetAsync(r.AccountId, r.From, r.To, ct);
        var data = ReportSources.FromLedger(await StartAsync(null, ct), view);
        return await DrawAsync(PrintDocumentKind.PartyLedger, data, r.TemplateId, r.Values, forPdf, $"ledger-{view.Code}", ct);
    }

    /// <summary>The templates a document can print with (its report's active ones) and what the report asks when printing.</summary>
    public async Task<PrintOptions> OptionsAsync(PrintDocumentKind kind, CancellationToken ct = default)
    {
        var (id, name, pack) = await settings.ReportForAsync(kind, ct);
        var choices = pack.Templates.Where(t => t.Active && !t.IsEmpty).Select(t => new PrintChoice(t.Id, t.Name, t.Paper, t.IsDefault)).ToList();
        return new PrintOptions(id, name, choices, pack.Prompts ?? []);
    }

    private async Task<PrintedDocument> DrawAsync(PrintDocumentKind kind, ReportData data, string? templateId, Dictionary<string, string?>? values,
        bool forPdf, string fileName, CancellationToken ct)
    {
        var (_, _, pack) = await settings.ReportForAsync(kind, ct);
        var t = Pick(pack, templateId);
        Ask(data, pack, values);
        var source = ReportSources.Get(pack.Source)!;
        var letterhead = t.Letterhead ? (await settings.GetLetterheadAsync(ct)).Design : null;
        var title = $"{PrintSettingsService.Document(kind).Label} {fileName}";
        var html = ReportRenderer.Render(t, source, data, letterhead, forPdf ? IPdfRenderer.AssetBase : BrowserAssetBase, title);
        return new PrintedDocument(html, t.Paper, SafeName(fileName)) { Template = t };
    }

    /// <summary>The template asked for (it must be switched on and have something on it), else the report's default.</summary>
    private static ReportTemplate Pick(ReportPack pack, string? templateId)
    {
        var t = templateId is { Length: > 0 }
            ? pack.Templates.FirstOrDefault(x => x.Id == templateId)
            : pack.Templates.FirstOrDefault(x => x.IsDefault) ?? pack.Templates.FirstOrDefault(x => x.Active && !x.IsEmpty);
        if (t is null || !t.Active || t.IsEmpty)
            throw ProblemException.BadRequest(PrintErrors.NothingToPrint,
                templateId is { Length: > 0 }
                    ? "This template is switched off or empty. Choose another one."
                    : "This report has no template to print. Switch one on in Reports & print.");
        return t;
    }

    private static void Ask(ReportData data, ReportPack pack, Dictionary<string, string?>? values)
    {
        foreach (var p in pack.Prompts ?? [])
        {
            var v = values?.FirstOrDefault(x => x.Key.Equals(p.Key, StringComparison.OrdinalIgnoreCase)).Value?.Trim();
            if (v is { Length: > 200 }) throw ReportRules.Invalid($"{p.Label} is at most 200 characters.");
            data.Set("ask." + p.Key, v);
        }
    }

    /// <summary>A list as the user sees it (list export), on A4 with the company's letterhead.</summary>
    public async Task<PrintedDocument> ListAsync(ListExportRequest r, CancellationToken ct = default)
    {
        ListExport.Validate(r, ListExportFormat.Pdf);
        var subtitle = string.IsNullOrWhiteSpace(r.Subtitle) ? null : r.Subtitle.Trim();
        var letterhead = await settings.GetLetterheadAsync(ct);
        var t = ReportStarters.ListTable(letterhead.ListPaper, r.Columns.Select(c => (c.Header, c.Number)).ToList(), ListExport.Weights(r), subtitle is not null, letterhead: true);
        var fields = r.Columns.Select((c, i) => new ReportField($"c{i}", c.Header, FieldType.Text)).ToList();
        var source = new ReportSource("list", "List", "core", "Lists",
            [.. ReportSources.Company, new ReportField("list.title", "Title", FieldType.Text), new ReportField("list.subtitle", "Filters", FieldType.Text)],
            [new ReportList("rows", "Rows", fields)]);
        var data = await StartAsync(null, ct);
        data.Set("list.title", r.Title.Trim()).Set("list.subtitle", subtitle);
        data.Lists["rows"] = r.Rows.Select(row => row.Select((v, i) => ($"c{i}", (object?)v)).ToArray()).Select(ReportData.Row).ToList();
        var html = ReportRenderer.Render(t, source, data, letterhead.Design, IPdfRenderer.AssetBase, r.Title);
        return new PrintedDocument(html, t.Paper, ListExport.FileName(r.Title, PrintFormat.Local(clock.UtcNow))) { Template = t };
    }

    /// <summary>A product's profile on the company's letterhead (item master "Product info print"), on the paper chosen for lists.</summary>
    public async Task<PrintedDocument> ProductAsync(Guid id, CancellationToken ct = default)
    {
        var p = await products.GetAsync(id, ct);
        var picture = p.HasImage ? (await products.GetImageAsync(id, ct))?.DataUrl : null;
        var def = p.Variants.First(v => v.IsDefault).Id;
        var code = (await barcodes.ListAsync(id, ct)).FirstOrDefault(c => c.IsActive && c.IsPrimary && c.VariantId == def && c.ProductUnitId is null)?.Code ?? p.Sku;
        string Qty(decimal? v) => v is { } q ? $"{q:0.###} {p.BaseUnitCode}" : "—";
        var facts = new (string Label, string? Value)[]
        {
            ("Type", p.Type switch
            {
                Core.Products.ProductType.Raw => "Raw material", Core.Products.ProductType.SemiFinished => "Semi-finished",
                Core.Products.ProductType.Finished => "Finished good", Core.Products.ProductType.Scrap => "Scrap",
                Core.Products.ProductType.Consumable => "Consumable", Core.Products.ProductType.Service => "Service", _ => "Trading",
            }), ("Category", p.CategoryPath), ("Family", p.FamilyName), ("Brand", p.Brand),
            ("Base unit", p.BaseUnitCode), ("Weight / piece", p.WeightPerPieceG is { } w ? $"{w:0.###} g" : null),
            ("Minimum level", Qty(p.MinimumLevel)), ("Reorder level", Qty(p.ReorderLevel)),
            ("Cost rate", p.CostRate is { } c ? PrintFormat.Money(c) : null), ("Tax %", p.TaxPercent is { } tax ? $"{tax:0.##}%" : "Company rate"),
            ("H.S. code", p.HsCode), ("Preferred vendor", p.PreferredVendorName),
            ("Batches", p.IsBatchTracked ? "Tracked" : "Not tracked"), ("Scan required", p.ScanRequired ? "Yes" : "No"),
            ("Status", p.IsActive ? "Active" : "Off"), ("External QR", p.ExternalQr),
            ("Colours / sizes", p.Variants.Count(v => !v.IsDefault && v.IsActive) is var n and > 0 ? n.ToString() : null), ("Notes", p.Notes),
        };
        var letterhead = await settings.GetLetterheadAsync(ct);
        var t = ReportStarters.ProductProfile(letterhead.ListPaper, facts.Select(f => f.Label).ToList(), picture, letterhead: true);
        var data = await StartAsync(null, ct);
        data.Set("p.name", p.Name).Set("p.sku", p.Sku).Set("p.nameUr", p.NameUr).Set("p.barcode", code)
            .Set("p.qr", JsonSerializer.Serialize(new { itemId = p.Id, itemCode = p.Sku, barcode = code, itemName = p.Name }));
        for (var i = 0; i < facts.Length; i++) data.Set($"p.f{i}", string.IsNullOrWhiteSpace(facts[i].Value) ? "—" : facts[i].Value);
        data.Lists["units"] = p.Units.Where(u => u.IsActive).Select(u => ReportData.Row(
            ("unit", u.IsBase ? $"{u.Code} (base)" : u.Code), ("holds", u.Definition), ("retail", u.Retail), ("wholesale", u.Wholesale), ("dealer", u.Dealer))).ToList();
        var fields = new List<ReportField>
        {
            new("p.name", "Name", FieldType.Text), new("p.sku", "SKU", FieldType.Text), new("p.nameUr", "Urdu name", FieldType.Text),
            new("p.barcode", "Barcode", FieldType.Text), new("p.qr", "QR", FieldType.Text),
        };
        fields.AddRange(facts.Select((f, i) => new ReportField($"p.f{i}", f.Label, FieldType.Text)));
        var source = new ReportSource("product", "Product", "products", "Products", [.. ReportSources.Company, .. fields],
            [new ReportList("units", "Units", [new("unit", "Unit", FieldType.Text), new("holds", "One holds", FieldType.Text),
                new("retail", "Retail", FieldType.Money), new("wholesale", "Wholesale", FieldType.Money), new("dealer", "Dealer", FieldType.Money)])]);
        var html = ReportRenderer.Render(t, source, data, letterhead.Design, BrowserAssetBase, $"{p.Name} ({p.Sku})");
        return new PrintedDocument(html, t.Paper, SafeName(p.Sku)) { Template = t };
    }

    public DateTime LocalNow() => PrintFormat.Local(clock.UtcNow);

    public async Task<byte[]> PdfAsync(PrintedDocument d, CancellationToken ct = default)
    {
        var t = d.Template!;
        var (w, h) = ReportRules.Sheet(t.Paper, t.Orientation);
        return await pdf.RenderSheetAsync(d.Html, w, t.Thermal ? null : h, ct);
    }

    // ---- Designer ----

    /// <summary>The sample values the designer draws with: the company's own letterhead and logo, made-up document values.</summary>
    public async Task<ReportSample> SampleAsync(string sourceKey, SampleSize size, CancellationToken ct = default)
    {
        var source = ReportSources.Get(sourceKey) ?? throw ReportRules.Invalid("There is no such module to report on.");
        var data = ReportSources.Sample(source.Key, await StartAsync(null, ct), Today(), size);
        return new ReportSample(data.Fields, data.Lists, data.LogoDataUrl);
    }

    /// <summary>An unsaved report's template on sample data, as it prints (the designer's Preview and PDF).</summary>
    public async Task<PrintedDocument> PreviewAsync(ReportPreviewRequest r, bool forPdf, CancellationToken ct = default)
    {
        var pack = ReportRules.Validate(r.Design);
        var t = (r.TemplateId is { Length: > 0 } ? pack.Templates.FirstOrDefault(x => x.Id == r.TemplateId) : null) ?? pack.Templates[0];
        var source = ReportSources.Get(pack.Source)!;
        var data = ReportSources.Sample(source.Key, await StartAsync(null, ct), Today(), Enum.IsDefined(r.Sample) ? r.Sample : SampleSize.Normal);
        foreach (var p in pack.Prompts ?? []) data.Set("ask." + p.Key, p.Label);
        var letterhead = !t.Letterhead ? null : r.Letterhead is { } l ? ReportRules.ValidateLetterhead(l) : (await settings.GetLetterheadAsync(ct)).Design;
        var html = ReportRenderer.Render(t, source, data, letterhead, forPdf ? IPdfRenderer.AssetBase : BrowserAssetBase, t.Name);
        return new PrintedDocument(html, t.Paper, SafeName(t.Name)) { Template = t };
    }

    /// <summary>The letterhead on a blank page: to look at while designing it, or to download and print letters on.</summary>
    public async Task<PrintedDocument> LetterheadAsync(LetterheadPreviewRequest r, bool forPdf, CancellationToken ct = default)
    {
        var design = ReportRules.ValidateLetterhead(r.Design);
        var company = await StartAsync(null, ct);
        if (r.Company is { } c)
        {
            var v = PrintSettingsService.CleanLetterhead(c);
            company.Set("company.name", v.PrintName ?? (await settings.GetLetterheadAsync(ct)).CompanyName).Set("company.nameUr", v.NameUr)
                .Set("company.tagline", v.Tagline).Set("company.address", v.Address).Set("company.phone", v.Phone).Set("company.email", v.Email)
                .Set("company.website", v.Website).Set("company.ntn", v.Ntn).Set("company.strn", v.Strn).Set("company.bank", v.BankDetails);
        }
        var paper = r.Paper is PaperSize.A5 or PaperSize.B5 ? r.Paper : PaperSize.A4;
        var blank = ReportStarters.Blank(ReportSources.SaleInvoice, paper, PageOrientation.Portrait) with
        {
            Top = ReportBand.Empty(), Sections = [], Bottom = ReportBand.Empty(), Footer = ReportBand.Empty(), Letterhead = true,
        };
        var html = ReportRenderer.Render(blank, ReportSources.All[0], company, design, forPdf ? IPdfRenderer.AssetBase : BrowserAssetBase, "Letterhead");
        return new PrintedDocument(html, paper, "letterhead") { Template = blank };
    }

    // ---- Data ----

    /// <summary>The company's values (letterhead, logo, branch, who prints and when) every report starts with.</summary>
    private async Task<ReportData> StartAsync(Guid? branchId, CancellationToken ct)
    {
        var l = await settings.GetLetterheadAsync(ct);
        var logo = await logos.GetAsync(ct);
        string? branchName = null, branchAddress = null;
        if (branchId is { } id)
        {
            var b = await db.Branches.AsNoTracking().Where(x => x.Id == id).Select(x => new { x.Name, x.Address, x.City }).FirstOrDefaultAsync(ct);
            if (b is not null) (branchName, branchAddress) = (b.Name, string.Join(", ", new[] { b.Address, b.City }.Where(x => !string.IsNullOrWhiteSpace(x))));
        }
        var user = tenant.UserId is { } uid ? await db.Users.AsNoTracking().Where(u => u.Id == uid).Select(u => u.FullName).FirstOrDefaultAsync(ct) : null;
        var company = new PrintLetterhead(l.PrintName ?? l.CompanyName, l.NameUr, l.Tagline, l.Address, l.Phone, l.Email, l.Website, l.Ntn, l.Strn,
            logo is null ? null : $"data:{logo.ContentType};base64,{Convert.ToBase64String(logo.Data)}", branchName,
            string.IsNullOrEmpty(branchAddress) ? null : branchAddress, l.BankDetails);
        return ReportSources.Start(company, PrintFormat.Local(clock.UtcNow), user);
    }

    private DateOnly Today() => DateOnly.FromDateTime(PrintFormat.Local(clock.UtcNow));

    private static string SafeName(string name) =>
        new string(name.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '-').ToArray());
}

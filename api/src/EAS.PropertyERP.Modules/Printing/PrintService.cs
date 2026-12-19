using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Printing;
using EAS.PropertyERP.Core.Sales;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts.Vouchers;
using EAS.PropertyERP.Modules.Products.Barcodes;
using EAS.PropertyERP.Modules.Sales;
using EAS.PropertyERP.Modules.Printing.Canvas;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Printing;

/// <summary>
/// Draws documents for printing (module 01d): HTML the browser prints, or a PDF from the same HTML. The documents are read
/// through their own services, so a user prints only what they may open.
/// </summary>
public sealed class PrintService(
    AppDbContext db, PrintSettingsService settings, CompanyLogoService logos, VoucherService vouchers, SaleService sales, IPdfRenderer pdf, IClock clock)
{
    /// <summary>Where the browser loads the Urdu font from (the app's own wwwroot).</summary>
    public const string BrowserAssetBase = "/";

    public async Task<PrintedDocument> VoucherAsync(Guid id, bool forPdf, CancellationToken ct = default)
    {
        var print = await vouchers.PrintAsync(id, ct);
        var v = print.Voucher;
        var model = new VoucherPrintModel(v.VoucherNo, v.VoucherType, v.Date, v.Narration, v.Reference, v.Amount,
            Stamp(v), v.CreatedBy, print.ShowBalance,
            v.Lines.Select(l => new VoucherPrintLine(l.AccountCode, l.AccountName, l.Narration, l.Debit, l.Credit,
                print.ShowBalance ? print.Balances.GetValueOrDefault(l.AccountId) : null)).ToList());
        var options = await settings.OptionsAsync(PrintDocumentKind.Voucher, ct);
        // The voucher's own type names it unless a title was saved.
        if (options.Title == PrintSettingsService.DefaultTitle(PrintDocumentKind.Voucher)) options = options with { Title = PrintDocuments.VoucherTitle(v.VoucherType) };
        var lh = await LetterheadAsync(v.BranchId, ct);
        var qr = QrText(lh, options.Title, v.VoucherNo, v.Date, v.Amount);
        return Draw(lh, options, PrintDesigns.Default, new PrintPage(v.VoucherNo, model.Stamp, o => PrintDocuments.Voucher(model, o), qr), forPdf, v.VoucherNo);
    }

    public async Task<PrintedDocument> SaleAsync(Guid id, bool forPdf, CancellationToken ct = default)
    {
        var s = await sales.GetAsync(id, ct);
        var model = ToModel(s);
        var number = s.InvoiceNo ?? "Draft";
        var lh = await LetterheadAsync(s.BranchId, ct);
        var options = await settings.OptionsAsync(PrintDocumentKind.SaleInvoice, ct);
        var qr = s.InvoiceNo is null ? null : QrText(lh, options.Title, s.InvoiceNo, s.Date, s.Total);
        return Draw(lh, options, PrintDesigns.Default, new PrintPage(number, model.Stamp, o => PrintDocuments.Invoice(model, o), qr), forPdf,
            s.InvoiceNo ?? $"draft-{s.Id:N}"[..14]);
    }

    /// <summary>The settings screen's preview: unsaved settings on sample data, so it works before any document exists.</summary>
    /// <param name="letterhead">An unsaved letterhead to show instead of the saved one.</param>
    /// <param name="blank">Only the letterhead and footer: a blank letterhead (A4 when the document prints on a roll).</param>
    public async Task<PrintedDocument> PreviewAsync(
        PrintDocumentKind kind, SavePrintSettingCommand command, SaveLetterheadCommand? letterhead = null, bool forPdf = false,
        bool blank = false, CancellationToken ct = default)
    {
        var options = PrintSettingsService.Validate(kind, command);
        var look = PrintDesigns.Default;
        var lh = await LetterheadAsync(null, ct);
        if (letterhead is not null)
        {
            var l = PrintSettingsService.CleanLetterhead(letterhead);
            lh = lh with
            {
                Name = l.PrintName ?? (await settings.GetLetterheadAsync(ct)).CompanyName, NameUr = l.NameUr, Tagline = l.Tagline, Address = l.Address,
                Phone = l.Phone, Email = l.Email, Website = l.Website, Ntn = l.Ntn, Strn = l.Strn, BankDetails = l.BankDetails,
            };
        }
        if (blank)
        {
            if (options.Thermal) options = options with { Paper = PaperSize.A4 };
            return Draw(lh, options, look, new PrintPage("", null, _ => "", null, Blank: true), forPdf, "letterhead");
        }
        var today = Today(clock);
        var page = kind == PrintDocumentKind.SaleInvoice
            ? new PrintPage("SI-0001", null, o => PrintDocuments.Invoice(SampleInvoice(clock), o), QrText(lh, options.Title, "SI-0001", today, 37_700))
            : new PrintPage("CPV-0001", null, o => PrintDocuments.Voucher(SampleVoucher(clock), o), QrText(lh, options.Title, "CPV-0001", today, 25_000));
        return Draw(lh, options, look, page, forPdf, "preview");
    }

    /// <summary>
    /// A designed template on sample data (the document designer): the page to edit on, or the document as it prints. The
    /// company's own letterhead and logo fill the company placeholders.
    /// </summary>
    public async Task<string> RenderTemplateAsync(CanvasRenderRequest r, bool forPdf, CancellationToken ct = default)
    {
        var design = CanvasTemplates.Validate(r.Design);
        var variant = Enum.IsDefined(r.Variant) ? r.Variant : SampleVariant.Normal;
        var data = CanvasSamples.Build(design.Doc, variant, Math.Abs(r.Seed) % 10_000, await LetterheadAsync(null, ct), Today(clock));
        return CanvasRenderer.Render(design, data, forPdf ? CanvasRenderMode.Print : r.Mode, forPdf ? IPdfRenderer.AssetBase : BrowserAssetBase);
    }

    public async Task<byte[]> TemplatePdfAsync(CanvasRenderRequest r, CancellationToken ct = default)
    {
        var html = await RenderTemplateAsync(r, true, ct);
        var page = CanvasTemplates.Validate(r.Design).Page;
        return await pdf.RenderSheetAsync(html, page.Width, page.Thermal ? null : page.Height, ct);
    }

    /// <summary>What a document's QR carries: who issued it, what it is, its date and amount (read by any phone camera).</summary>
    private static string QrText(PrintLetterhead lh, string title, string number, DateOnly date, decimal amount) =>
        $"{lh.Name}\n{title} {number}\nDate {PrintFormat.Date(date)}\nAmount Rs {PrintFormat.Money(amount)}";

    public Task<byte[]> PdfAsync(PrintedDocument document, CancellationToken ct = default) => pdf.RenderAsync(document.Html, document.Paper, ct);

    private PrintedDocument Draw(PrintLetterhead lh, PrintOptions options, PrintDesign design, PrintPage page, bool forPdf, string fileName) =>
        new(PrintLayout.Render(lh, options, page, forPdf ? IPdfRenderer.AssetBase : BrowserAssetBase, clock.UtcNow, design), options.Paper, SafeName(fileName));

    private async Task<PrintLetterhead> LetterheadAsync(Guid? branchId, CancellationToken ct)
    {
        var l = await settings.GetLetterheadAsync(ct);
        var logo = await logos.GetAsync(ct);
        string? branchLine = null;
        if (branchId is { } id)
        {
            var b = await db.Branches.AsNoTracking().Where(x => x.Id == id).Select(x => new { x.Name, x.Address, x.City, x.Phone, x.IsHeadOffice }).FirstOrDefaultAsync(ct);
            if (b is { IsHeadOffice: false })
                branchLine = string.Join(" · ", new[] { $"Branch: {b.Name}", b.Address, b.City, b.Phone }.Where(x => !string.IsNullOrWhiteSpace(x)));
        }
        return new PrintLetterhead(l.PrintName ?? l.CompanyName, l.NameUr, l.Tagline, l.Address, l.Phone, l.Email, l.Website, l.Ntn, l.Strn,
            logo is null ? null : $"data:{logo.ContentType};base64,{Convert.ToBase64String(logo.Data)}", branchLine, l.BankDetails);
    }

    public static InvoicePrintModel ToModel(SaleDetail s)
    {
        var walkIn = s.CustomerPartyId is null;
        return new InvoicePrintModel(
            s.InvoiceNo ?? "Draft", s.Date, s.DueDate,
            walkIn ? (s.WalkInName is { Length: > 0 } ? s.WalkInName : "Walk-in customer") : s.CustomerName,
            walkIn ? null : s.CustomerNameUr, walkIn ? s.WalkInPhone : s.CustomerPhone, walkIn ? null : s.CustomerAddress, walkIn,
            s.CustomerRef, s.BiltyNo, s.VehicleNo, s.BranchName, s.StoreName,
            s.Lines.OrderBy(l => l.LineNo).Select(l => new InvoicePrintLine(l.VariantSku is { Length: > 0 } ? l.VariantSku : l.Sku, l.ProductName,
                l.ProductNameUr, l.VariantName, l.Qty, l.UnitCode, l.Rate, l.DiscountAmount, l.Amount)).ToList(),
            s.Subtotal, s.Discount, s.Freight, s.Total, s.ReceivedAmount, walkIn ? null : s.CustomerBalance, s.Notes,
            s.Status switch { SaleStatus.Draft => "Draft", SaleStatus.Cancelled => "Cancelled", _ => null });
    }

    /// <summary>Reversed (by which voucher, why), or the reversal of which voucher.</summary>
    private static string? Stamp(VoucherDetails v) =>
        v.Status == JournalStatus.Reversed
            ? "Reversed" + (v.ReversedBy is { } by ? $" by {by.VoucherNo}" : "") + (v.ReversalReason is { Length: > 0 } r ? $" — {r}" : "")
            : v.ReversalOf is { } of ? $"Reversal of {of.VoucherNo}" : null;

    private static string SafeName(string name) =>
        new string(name.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '-').ToArray());

    private static DateOnly Today(IClock clock) => DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);

    public static InvoicePrintModel SampleInvoice(IClock clock) => new(
        "SI-0001", Today(clock), Today(clock).AddDays(30), "Al-Madina Hardware", "المدینہ ہارڈویئر", "0300-1234567", "Shop 12, Main Bazar, Lahore",
        false, "PO-778", "B-4521", "LEA-1234", "Head office", "Main store",
        [
            new("BR-HNG-01", "Brass door handle", "پیتل دروازے کا ہینڈل", "Antique · 8 inch", 24, "pcs", 850, 0, 20_400),
            new("BR-KNB-02", "Brass cabinet knob", "پیتل کیبنٹ ناب", "Gold", 100, "pcs", 120, 600, 11_400),
            new("BR-HNG-03", "Brass hinge", "پیتل قبضہ", null, 12, "pair", 450, 0, 5_400),
        ],
        37_800, 600, 500, 37_700, 10_000, 15_250, "Deliver to the back gate.", null);

    public static VoucherPrintModel SampleVoucher(IClock clock) => new(
        "CPV-0001", VoucherTypes.CashPayment, Today(clock), "Paid for brass sheet purchase", "INV-5521", 25_000, null, "Accounts",
        false,
        [
            new("2010-001", "Pak Metals (vendor)", "Brass sheet, invoice 5521", 25_000, 0, null),
            new("1010-001", "Cash in hand", null, 0, 25_000, null),
        ]);
}

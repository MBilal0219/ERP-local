using EAS.PropertyERP.Core.Products;
using static EAS.PropertyERP.Modules.Products.Labels.LabelElementKind;

namespace EAS.PropertyERP.Modules.Products.Labels;

/// <summary>Built-in designs (module 06b §5). A company copies one and edits the copy; these never change under it.</summary>
public static class LabelStarters
{
    private static readonly LabelSheet Roll = new();

    private static LabelElement Code(string id, decimal x, decimal y, decimal w, decimal h, BarcodeSymbology s = BarcodeSymbology.Code128,
        bool logo = false, QrContent? content = null) =>
        new(id, LabelElementKind.Code, x, y, w, h, s, content ?? (LabelRules.IsSquare(s) ? QrContent.Code : null), Logo: logo);

    private static LabelElement Field(string id, string field, decimal x, decimal y, decimal w, decimal h, decimal pt,
        bool bold = false, LabelAlign align = LabelAlign.Start, int lines = 1) =>
        new(id, LabelElementKind.Field, x, y, w, h, Field: field, FontPt: pt, Bold: bold, Align: align, MaxLines: lines);

    private static LabelElement Text(string id, string text, decimal x, decimal y, decimal w, decimal h, decimal pt,
        bool bold = false, LabelAlign align = LabelAlign.Start) =>
        new(id, LabelElementKind.Text, x, y, w, h, Text: text, FontPt: pt, Bold: bold, Align: align);

    public static readonly IReadOnlyList<LabelStarter> All =
    [
        new("item", "Item label", "Name, barcode, SKU and price on a 50 × 25 mm roll label.", BarcodeTargetType.Variant, 50, 25,
            new(Roll, [
                Field("name", LabelFields.Name, 1.5m, 1.2m, 47, 4.5m, 8, bold: true),
                Code("code", 1.5m, 6.2m, 47, 12.5m),
                Field("sku", LabelFields.Sku, 1.5m, 19.5m, 26, 4, 6.5m),
                Field("price", LabelFields.Price, 28, 19.2m, 20.5m, 4.5m, 9, bold: true, align: LabelAlign.End),
            ])),
        new("pack", "Pack label", "For a box or dozen: what it holds, and the pack's own code.", BarcodeTargetType.Variant, 50, 25,
            new(Roll, [
                Field("name", LabelFields.Name, 1.5m, 1.2m, 47, 4.5m, 8, bold: true),
                Code("code", 1.5m, 6.2m, 47, 12),
                Field("pack", LabelFields.Pack, 1.5m, 19.2m, 30, 4.5m, 7.5m, bold: true),
                Field("price", LabelFields.Price, 32, 19.2m, 16.5m, 4.5m, 8, align: LabelAlign.End),
            ])),
        new("carton", "Carton label", "100 × 50 mm for cartons: logo, company, item, a big barcode and a QR.", BarcodeTargetType.Variant, 100, 50,
            new(Roll, [
                new("logo", Logo, 2, 2, 14, 14),
                Field("company", LabelFields.Company, 18, 2.5m, 80, 5, 9, bold: true),
                Field("name", LabelFields.Name, 18, 8.5m, 80, 8, 13, bold: true),
                Code("code", 2, 19, 66, 22),
                Code("qr", 72, 18, 26, 26, BarcodeSymbology.QrCode, logo: true),
                Field("pack", LabelFields.Pack, 2, 43.5m, 66, 5, 9, bold: true),
                new("rule", Line, 2, 17.2m, 96, 0, StrokeMm: 0.3m),
            ])),
        new("batch", "Batch label", "Batch number and date with the item's code, 60 × 40 mm.", BarcodeTargetType.Batch, 60, 40,
            new(Roll, [
                Field("name", LabelFields.Name, 2, 1.5m, 56, 5, 9, bold: true),
                Text("batch-l", "Batch", 2, 7.5m, 12, 4, 7),
                Field("batch", LabelFields.Batch, 14, 7.2m, 44, 4.5m, 9, bold: true),
                Text("date-l", "Date", 2, 12.5m, 12, 4, 7),
                Field("date", LabelFields.Date, 14, 12.2m, 44, 4.5m, 8),
                Code("code", 2, 18, 56, 16),
                Field("sku", LabelFields.Sku, 2, 35, 56, 4, 6.5m, align: LabelAlign.Center),
            ])),
        new("rack", "Rack / bin label", "Big store name and a QR to scan the rack, 100 × 50 mm.", BarcodeTargetType.Store, 100, 50,
            new(Roll, [
                Field("store", LabelFields.Store, 3, 4, 62, 26, 28, bold: true, lines: 2),
                Field("code", LabelFields.Code, 3, 34, 62, 8, 12),
                Code("qr", 68, 6, 30, 30, BarcodeSymbology.QrCode),
                new("box", Box, 1, 1, 98, 48, StrokeMm: 0.5m),
            ])),
        new("asset", "Asset tag", "Company and a QR for tools and machines, 50 × 25 mm.", BarcodeTargetType.Asset, 50, 25,
            new(Roll, [
                Code("qr", 1.5m, 1.5m, 22, 22, BarcodeSymbology.QrCode),
                Text("owner", "Property of", 25, 2, 23.5m, 4, 6),
                Field("company", LabelFields.Company, 25, 6, 23.5m, 8, 8, bold: true, lines: 2),
                Field("code", LabelFields.Code, 25, 17, 23.5m, 5, 7, bold: true),
            ])),
        new("qr", "QR sticker", "A QR with the company logo and the SKU, 40 × 30 mm.", BarcodeTargetType.Variant, 40, 30,
            new(Roll, [
                Code("qr", 9.5m, 1, 21, 21, BarcodeSymbology.QrCode, logo: true),
                Field("sku", LabelFields.Sku, 1, 22.5m, 38, 3.5m, 7, bold: true, align: LabelAlign.Center),
                Field("name", LabelFields.Name, 1, 26, 38, 3.5m, 5.5m, align: LabelAlign.Center),
            ])),
    ];

    public static LabelStarter? Find(string key) => All.FirstOrDefault(s => s.Key == key);
}

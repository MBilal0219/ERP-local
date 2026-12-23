using System.Globalization;
using ClosedXML.Excel;
using EAS.PropertyERP.Modules.Printing.Reports;

namespace EAS.PropertyERP.Modules.Printing;

public enum ListExportFormat { Excel = 1, Pdf = 2 }

/// <param name="Number">A number column: right-aligned, and a real number in Excel when the text is one ("1,840.00").</param>
public sealed record ListExportColumn(string Header, bool Number = false);

/// <summary>
/// A list as the user sees it on screen (its visible columns, filtered and sorted rows, cell text as shown), to save as Excel
/// or as a PDF on the letterhead. The rows come from the browser: the user already has them, so exporting reveals nothing new.
/// </summary>
/// <param name="Subtitle">What the list is narrowed to ("Status: Posted · search 'noor'"), printed under the title.</param>
public sealed record ListExportRequest(string Title, string? Subtitle, IReadOnlyList<ListExportColumn> Columns, IReadOnlyList<IReadOnlyList<string?>> Rows);

/// <summary>List export (central service): the checks every export passes, and the Excel workbook.</summary>
public static class ListExport
{
    public const int MaxRows = 20_000;
    public const int MaxPdfRows = 3_000;   // shortcut: a PDF this long takes headless Chrome seconds; past it, Excel
    private const int MaxColumns = 40;
    private const int MaxCell = 2_000;

    public const string ExcelType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static void Validate(ListExportRequest r, ListExportFormat format)
    {
        if (string.IsNullOrWhiteSpace(r.Title) || r.Title.Length > 120) throw ReportRules.Invalid("The list needs a title of at most 120 characters.");
        if (r.Subtitle is { Length: > 500 }) throw ReportRules.Invalid("The filter line is at most 500 characters.");
        if (r.Columns is not { Count: > 0 and <= MaxColumns }) throw ReportRules.Invalid($"Export 1 to {MaxColumns} columns.");
        if (r.Columns.Any(c => c.Header is null || c.Header.Length > 100)) throw ReportRules.Invalid("A column heading is at most 100 characters.");
        if (r.Rows is null || r.Rows.Count > MaxRows) throw ReportRules.Invalid($"Export at most {MaxRows:N0} rows. Narrow the list with its filters.");
        if (format == ListExportFormat.Pdf && r.Rows.Count > MaxPdfRows)
            throw ReportRules.Invalid($"A PDF holds at most {MaxPdfRows:N0} rows. Save it as Excel, or narrow the list with its filters.");
        if (r.Rows.Any(row => row is null || row.Count != r.Columns.Count)) throw ReportRules.Invalid("Every row needs one value for each column.");
        if (r.Rows.Any(row => row.Any(v => v is { Length: > MaxCell }))) throw ReportRules.Invalid($"A value is at most {MaxCell:N0} characters.");
    }

    /// <summary>A file name from the title and today ("Sales-invoices-2026-12-23").</summary>
    public static string FileName(string title, DateTime today) =>
        new string(title.Trim().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-') + "-" + today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>How wide each column prints, in shares of the page: by its longest text (heading or the first rows), within limits.</summary>
    public static IReadOnlyList<decimal> Weights(ListExportRequest r) =>
        r.Columns.Select((c, i) => (decimal)Math.Clamp(r.Rows.Take(200).Select(row => row[i]?.Length ?? 0).Append(c.Header.Length).Max(), 4, 40)).ToList();

    /// <summary>
    /// The workbook: title and filter line on top, then the headings (bold, frozen, with Excel's filter buttons) and the rows.
    /// Number columns hold real numbers when the text is one, so they add up in Excel.
    /// </summary>
    public static byte[] Excel(ListExportRequest r, DateTime printedAt)
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet(SheetName(r.Title));
        ws.Cell(1, 1).Value = r.Title;
        ws.Cell(1, 1).Style.Font.SetBold().Font.SetFontSize(14);
        var line = string.IsNullOrWhiteSpace(r.Subtitle) ? "" : r.Subtitle.Trim() + " · ";
        ws.Cell(2, 1).Value = $"{line}Saved {printedAt.ToString("dd-MMM-yyyy HH:mm", CultureInfo.InvariantCulture)}";
        ws.Cell(2, 1).Style.Font.SetFontColor(XLColor.Gray);

        const int head = 4;
        for (var c = 0; c < r.Columns.Count; c++)
        {
            var cell = ws.Cell(head, c + 1);
            cell.Value = r.Columns[c].Header;
            cell.Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml("#F1F5F4"));
            if (r.Columns[c].Number) cell.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Right);
        }
        for (var i = 0; i < r.Rows.Count; i++)
            for (var c = 0; c < r.Columns.Count; c++)
            {
                var text = r.Rows[i][c];
                if (string.IsNullOrEmpty(text)) continue;
                var cell = ws.Cell(head + 1 + i, c + 1);
                // Setting a string stores text, never a formula: a value like "=HYPERLINK(...)" stays harmless.
                if (r.Columns[c].Number && decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var n))
                {
                    cell.Value = n;
                    cell.Style.NumberFormat.Format = text.Contains('.') ? "#,##0.00" : "#,##0";
                }
                else
                {
                    cell.Value = text;
                    if (r.Columns[c].Number) cell.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Right);
                }
            }

        var last = head + Math.Max(r.Rows.Count, 1);
        ws.Range(head, 1, last, r.Columns.Count).SetAutoFilter();
        ws.SheetView.FreezeRows(head);
        ws.Columns(1, r.Columns.Count).AdjustToContents(head, last);
        foreach (var col in ws.Columns(1, r.Columns.Count)) col.Width = Math.Min(col.Width + 2, 60);

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    /// <summary>Excel sheet names: at most 31 characters, none of : \ / ? * [ ].</summary>
    private static string SheetName(string title)
    {
        var name = new string(title.Where(c => c is not (':' or '\\' or '/' or '?' or '*' or '[' or ']')).ToArray()).Trim();
        return name.Length == 0 ? "List" : name[..Math.Min(31, name.Length)];
    }
}

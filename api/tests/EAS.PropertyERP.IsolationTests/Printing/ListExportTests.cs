using ClosedXML.Excel;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Modules.Printing;

namespace EAS.PropertyERP.IsolationTests.Printing;

/// <summary>List export (central service): the workbook a list saves as, and the limits every export passes.</summary>
public class ListExportTests
{
    private static ListExportRequest Request(int rows = 2) => new("Sales invoices", "Status: Posted",
        [new ListExportColumn("Number"), new ListExportColumn("Total", Number: true), new ListExportColumn("Qty", Number: true)],
        Enumerable.Range(0, rows).Select(i => (IReadOnlyList<string?>)[i == 0 ? "=HYPERLINK(\"x\")" : $"INV-{i}", i == 0 ? "1,840.00" : "25", "15 Pcs"]).ToList());

    [Fact]
    public void The_workbook_holds_numbers_as_numbers_text_as_text_and_freezes_the_headings()
    {
        using var wb = new XLWorkbook(new MemoryStream(ListExport.Excel(Request(), new DateTime(2026, 12, 23, 11, 0, 0))));
        var ws = wb.Worksheet(1);
        Assert.Equal("Sales invoices", ws.Cell(1, 1).GetString());
        Assert.StartsWith("Status: Posted · Saved 23-Dec-2026", ws.Cell(2, 1).GetString());
        Assert.Equal("Total", ws.Cell(4, 2).GetString());
        Assert.Equal(4, ws.SheetView.SplitRow);

        Assert.Equal(1840m, ws.Cell(5, 2).GetValue<decimal>());          // "1,840.00" adds up in Excel
        Assert.Equal("#,##0.00", ws.Cell(5, 2).Style.NumberFormat.Format);
        Assert.Equal(25m, ws.Cell(6, 2).GetValue<decimal>());
        Assert.Equal("15 Pcs", ws.Cell(5, 3).GetString());                // not a number: stays as shown
        Assert.False(ws.Cell(5, 1).HasFormula);                           // a value that looks like a formula stays text
        Assert.Equal("=HYPERLINK(\"x\")", ws.Cell(5, 1).GetString());
    }

    [Fact]
    public void An_export_needs_a_title_matching_rows_and_a_pdf_stops_at_its_row_limit()
    {
        ListExport.Validate(Request(), ListExportFormat.Pdf);
        Assert.Throws<ProblemException>(() => ListExport.Validate(Request() with { Title = " " }, ListExportFormat.Excel));
        Assert.Throws<ProblemException>(() => ListExport.Validate(Request() with { Rows = [["only one"]] }, ListExportFormat.Excel));

        var big = Request(ListExport.MaxPdfRows + 1);
        ListExport.Validate(big, ListExportFormat.Excel);                 // Excel takes it
        var refused = Assert.Throws<ProblemException>(() => ListExport.Validate(big, ListExportFormat.Pdf));
        Assert.Contains("Save it as Excel", refused.Message);
        Assert.Equal("Sales-invoices-2026-12-23", ListExport.FileName("Sales invoices", new DateTime(2026, 12, 23)));
    }
}

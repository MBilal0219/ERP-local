using System.Text.Json.Serialization;
using EAS.PropertyERP.Core.Printing;
using EAS.PropertyERP.Modules.Printing.Reports;

namespace EAS.PropertyERP.Modules.Printing;

public static class PrintErrors
{
    public const string Invalid = "print_settings_invalid";
    public const string UnknownDocument = "print_document_unknown";
    public const string ReportNotFound = "print_report_not_found";
    public const string ReportInUse = "print_report_in_use";
    public const string ReportIsDefault = "print_report_default";
    public const string NothingToPrint = "print_nothing_to_print";
}

/// <summary>The letterhead as printed: the company's details, resolved (name falls back to the company's name).</summary>
public sealed record PrintLetterhead(
    string Name, string? NameUr, string? Tagline, string? Address, string? Phone, string? Email, string? Website, string? Ntn, string? Strn,
    string? LogoDataUrl, string? BranchName = null, string? BranchAddress = null, string? BankDetails = null);

/// <summary>The company's letterhead: its details (<paramref name="CompanyName"/> is the company's own name) and its design.</summary>
public sealed record LetterheadItem(
    string CompanyName, string? PrintName, string? NameUr, string? Tagline, string? Address, string? Phone, string? Email, string? Website,
    string? Ntn, string? Strn, bool HasLogo, string? BankDetails, LetterheadDesign Design, PaperSize ListPaper = PaperSize.A4);

/// <param name="Design">Null = keep the saved design.</param>
public sealed record SaveLetterheadCommand(
    string? PrintName, string? NameUr, string? Tagline, string? Address, string? Phone, string? Email, string? Website, string? Ntn, string? Strn,
    string? BankDetails = null, LetterheadDesign? Design = null);

/// <summary>The sheet every list export prints on: A4, A5 or B5 (always portrait).</summary>
public sealed record SaveListPaperCommand(PaperSize Paper);

/// <summary>One template of a report as the library lists it.</summary>
public sealed record ReportTemplateSummary(string Id, string Name, PaperSize Paper, PageOrientation Orientation, ReportTheme Theme, bool Active, bool IsDefault, bool IsEmpty);

/// <param name="UsedBy">The documents set to print with it (labels such as "Sale invoice").</param>
public sealed record ReportListItem(
    Guid Id, string Name, string Source, string SourceLabel, string ModuleLabel, bool IsSystem, IReadOnlyList<ReportTemplateSummary> Templates,
    DateTimeOffset UpdatedAt, IReadOnlyList<string> UsedBy);

public sealed record ReportItem(Guid Id, string Name, bool IsSystem, ReportPack Design, DateTimeOffset UpdatedAt, IReadOnlyList<string> UsedBy);

public sealed record SaveReportCommand(string Name, ReportPack Design);

/// <summary>What the designer offers: the data sources with their fields and lists, the company's fields and the date formats.</summary>
public sealed record ReportMeta(IReadOnlyList<ReportSource> Sources, IReadOnlyList<ReportField> Company, IReadOnlyList<string> DateFormats, string DefaultDateFormat);

/// <summary>Sample values the designer draws a design with (numbers as numbers, dates as yyyy-MM-dd).</summary>
public sealed record ReportSample(IReadOnlyDictionary<string, object?> Fields, IReadOnlyDictionary<string, List<Dictionary<string, object?>>> Lists, string? Logo);

/// <summary>An unsaved report's template drawn on sample data (the designer's Preview and PDF).</summary>
public sealed record ReportPreviewRequest(ReportPack Design, string? TemplateId = null, SampleSize Sample = SampleSize.Normal, LetterheadDesign? Letterhead = null);

/// <summary>An unsaved letterhead on a blank A4 page (or A5), to look at or download.</summary>
public sealed record LetterheadPreviewRequest(LetterheadDesign Design, SaveLetterheadCommand? Company = null, PaperSize Paper = PaperSize.A4);

/// <summary>A template a document can print with, and the values the report asks for when printing.</summary>
public sealed record PrintChoice(string Id, string Name, PaperSize Paper, bool IsDefault);

public sealed record PrintOptions(Guid ReportId, string ReportName, IReadOnlyList<PrintChoice> Templates, IReadOnlyList<ReportPrompt> Prompts);

/// <param name="TemplateId">Null = the report's default template.</param>
/// <param name="Values">The values asked when printing (key = the prompt's key).</param>
public sealed record PrintRequest(string? TemplateId = null, Dictionary<string, string?>? Values = null);

public sealed record LedgerPrintRequest(Guid AccountId, DateOnly From, DateOnly To, string? TemplateId = null, Dictionary<string, string?>? Values = null);

/// <summary>Which report a document prints with. <paramref name="ReportId"/> null = its default report.</summary>
public sealed record ReportAssignment(PrintDocumentKind Kind, string Source, string Label, Guid? ReportId);

public sealed record SaveAssignmentCommand(Guid? ReportId);

/// <summary>A drawn document: its HTML and paper (a roll is cut as long as it is), and the template it was drawn with.</summary>
public sealed record PrintedDocument(string Html, PaperSize Paper, string FileName)
{
    [JsonIgnore] public ReportTemplate? Template { get; init; }
}

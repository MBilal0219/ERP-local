using EAS.PropertyERP.Core.Printing;

namespace EAS.PropertyERP.Modules.Printing;

public static class PrintErrors
{
    public const string Invalid = "print_settings_invalid";
    public const string UnknownDocument = "print_document_unknown";
    public const string TemplateNotFound = "print_template_not_found";
    public const string TemplateInUse = "print_template_in_use";
}

/// <summary>The company's letterhead as every printed document shows it. <paramref name="CompanyName"/> is the company's own name.</summary>
public sealed record LetterheadItem(
    string CompanyName, string? PrintName, string? NameUr, string? Tagline, string? Address, string? Phone, string? Email, string? Website,
    string? Ntn, string? Strn, bool HasLogo, string? BankDetails = null);

public sealed record SaveLetterheadCommand(
    string? PrintName, string? NameUr, string? Tagline, string? Address, string? Phone, string? Email, string? Website, string? Ntn, string? Strn,
    string? BankDetails = null);

/// <param name="Saved">False = nothing saved for this document yet; the values are its defaults.</param>
public sealed record PrintSettingItem(
    PrintDocumentKind Kind, string DefaultTitle, PaperSize Paper, string? Title, bool ShowLogo, bool ShowUrdu, string? Terms, string? Footer,
    IReadOnlyList<string> Signatures, int Copies, bool Saved, DocumentLayout Layout, Guid? TemplateId = null);

/// <param name="Layout">Null = the defaults (margins normal, amount in words on, no watermark).</param>
public sealed record SavePrintSettingCommand(
    PaperSize Paper, string? Title, bool ShowLogo, bool ShowUrdu, string? Terms, string? Footer, IReadOnlyList<string>? Signatures, int Copies,
    DocumentLayout? Layout = null, Guid? TemplateId = null);

/// <summary>A print template in the list: what it started from, its colour, and which documents print with it.</summary>
public sealed record PrintTemplateListItem(Guid Id, string Name, DesignPreset Preset, string Color, DateTimeOffset UpdatedAt, IReadOnlyList<PrintDocumentKind> UsedBy);

public sealed record PrintTemplateItem(Guid Id, string Name, PrintDesign Design, DateTimeOffset UpdatedAt, IReadOnlyList<PrintDocumentKind> UsedBy);

/// <summary>A new template: from a ready design (Blank, Classic, Modern, Minimal) or a copy of another template.</summary>
public sealed record CreatePrintTemplateCommand(string Name, DesignPreset? Preset = null, Guid? CopyOf = null);

public sealed record SavePrintTemplateCommand(string Name, PrintDesign Design);

public sealed record PrintPresetItem(DesignPreset Preset, PrintDesign Design);

/// <summary>A document drawn for printing: its HTML (print in the browser) and the paper it is laid out for.</summary>
public sealed record PrintedDocument(string Html, PaperSize Paper, string FileName);

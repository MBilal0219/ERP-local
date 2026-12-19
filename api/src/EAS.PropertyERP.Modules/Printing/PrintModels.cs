using EAS.PropertyERP.Core.Printing;

namespace EAS.PropertyERP.Modules.Printing;

public static class PrintErrors
{
    public const string Invalid = "print_settings_invalid";
    public const string UnknownDocument = "print_document_unknown";
}

/// <summary>The company's letterhead as every printed document shows it. <paramref name="CompanyName"/> is the company's own name.</summary>
public sealed record LetterheadItem(
    string CompanyName, string? PrintName, string? NameUr, string? Tagline, string? Address, string? Phone, string? Email, string? Website,
    string? Ntn, string? Strn, bool HasLogo);

public sealed record SaveLetterheadCommand(
    string? PrintName, string? NameUr, string? Tagline, string? Address, string? Phone, string? Email, string? Website, string? Ntn, string? Strn);

/// <param name="Saved">False = nothing saved for this document yet; the values are its defaults.</param>
public sealed record PrintSettingItem(
    PrintDocumentKind Kind, string DefaultTitle, PaperSize Paper, string? Title, bool ShowLogo, bool ShowUrdu, string? Terms, string? Footer,
    IReadOnlyList<string> Signatures, int Copies, bool Saved);

public sealed record SavePrintSettingCommand(
    PaperSize Paper, string? Title, bool ShowLogo, bool ShowUrdu, string? Terms, string? Footer, IReadOnlyList<string>? Signatures, int Copies);

/// <summary>A document drawn for printing: its HTML (print in the browser) and the paper it is laid out for.</summary>
public sealed record PrintedDocument(string Html, PaperSize Paper, string FileName);

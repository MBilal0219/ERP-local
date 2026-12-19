using EAS.PropertyERP.Modules.Printing.Canvas;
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
public sealed record PrintTemplateListItem(
    Guid Id, string Name, CanvasDocType Doc, PageFormat Format, string Starter, DateTimeOffset UpdatedAt, IReadOnlyList<PrintDocumentKind> UsedBy);

public sealed record PrintTemplateItem(Guid Id, string Name, CanvasTemplate Design, DateTimeOffset UpdatedAt, IReadOnlyList<PrintDocumentKind> UsedBy);

/// <summary>A new template: a ready design (<see cref="CanvasStarters"/>) on a page, or a copy of another template.</summary>
public sealed record CreatePrintTemplateCommand(
    string Name, string? Starter = null, PageFormat? Format = null, PageOrientation? Orientation = null, decimal? Width = null, decimal? Height = null,
    CanvasDocType? Doc = null, Guid? CopyOf = null);

public sealed record SavePrintTemplateCommand(string Name, CanvasTemplate Design);

/// <summary>A design drawn on sample data: the page to edit on, or the document as it prints.</summary>
public sealed record CanvasRenderRequest(CanvasTemplate Design, SampleVariant Variant = SampleVariant.Normal, int Seed = 1, CanvasRenderMode Mode = CanvasRenderMode.Edit);

/// <summary>What the designer offers: the ready designs, and per kind of document its placeholders and lists.</summary>
public sealed record CanvasMeta(
    IReadOnlyList<CanvasStarter> Starters, IReadOnlyDictionary<CanvasDocType, IReadOnlyList<CanvasField>> Fields,
    IReadOnlyDictionary<CanvasDocType, IReadOnlyList<string>> Lists);

public sealed record PrintedDocument(string Html, PaperSize Paper, string FileName);

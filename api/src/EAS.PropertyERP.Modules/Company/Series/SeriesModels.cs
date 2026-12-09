using EAS.PropertyERP.Core.Company;

namespace EAS.PropertyERP.Modules.Company.Series;

public sealed record DocumentTypeItem(string Code, string Name, string Module);

/// <summary>Used: a number was already taken (the series can no longer be deleted or change its reset).</summary>
public sealed record SeriesItem(
    Guid Id, Guid? BranchId, string? BranchName, string DocumentType, string DocumentName, string Name, string Prefix, string? Suffix,
    int Digits, SeriesReset Reset, bool IsActive, string? Remarks, bool Used, string Next);

/// <summary>FyCode: today's financial year as {FY} prints it ("2627"), for the form's live sample; null without one.</summary>
public sealed record SeriesSetup(IReadOnlyList<DocumentTypeItem> Types, IReadOnlyList<SeriesItem> Series, string? FyCode);

public sealed record SaveSeriesCommand(
    Guid? BranchId, string DocumentType, string Name, string Prefix, string? Suffix, int Digits, SeriesReset Reset, bool IsActive, string? Remarks);

/// <summary>A number taken from a series.</summary>
public sealed record SeriesNumber(Guid SeriesId, int Number, string Text);

/// <summary>What the next document will be numbered (not reserved: the save takes the real one).</summary>
public sealed record SeriesPreview(string Text, string SeriesName);

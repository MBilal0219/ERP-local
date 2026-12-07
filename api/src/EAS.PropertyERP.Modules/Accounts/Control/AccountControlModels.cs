using EAS.PropertyERP.Core.Accounts;

namespace EAS.PropertyERP.Modules.Accounts.Control;

/// <param name="HasSaved">False = the defaults are shown and nothing is saved yet ("DEFAULTS · UNSAVED").</param>
public sealed record AccountControlItem(
    bool HasSaved, bool IsActive, bool UseMainGroup, bool UseGroup, int MaxGroupDepth, bool RequireAllEnabledLevels, bool AllowDirectAccountUnderControl,
    bool UseAccountClass, bool ShowExtraDetails, bool UseCountry, bool UseCurrency, string SalePersonLabel, bool MultiSalePerson,
    IReadOnlyList<Guid> SalePersonControlIds, bool DayBookPrintBalance, DateTimeOffset? UpdatedAt, string? UpdatedBy);

public sealed record SaveAccountControlCommand(
    bool IsActive, bool UseMainGroup, bool UseGroup, int MaxGroupDepth, bool RequireAllEnabledLevels, bool AllowDirectAccountUnderControl,
    bool UseAccountClass, bool ShowExtraDetails, bool UseCountry, bool UseCurrency, string? SalePersonLabel, bool MultiSalePerson,
    IReadOnlyList<Guid>? SalePersonControlIds, bool DayBookPrintBalance);

/// <summary>Per level: how many nodes, and whether the level is on.</summary>
public sealed record LevelMetric(AccountRole Role, string Label, int Count, bool Enabled);

/// <summary>Header of the Structure Designer: counts per level, data health and dashboard balances.</summary>
public sealed record StructureSummary(
    IReadOnlyList<LevelMetric> Levels, int HierarchyIssues, int PostingIssues, int PostingAccounts, decimal TotalBalance,
    decimal Receivable, decimal Payable);

/// <summary>One check of an audit and the nodes that fail it.</summary>
public sealed record AuditCheck(string Kind, string Title, string Description, IReadOnlyList<AuditRow> Rows);

public sealed record AuditRow(Guid Id, string Code, string Name, string Path, AccountRole Role, string Message);

public sealed record ChangeHistoryItem(Guid Id, DateTimeOffset At, string Action, Guid? EntityId, string? User, string? ChangesJson);

public enum MigrationMode
{
    /// <summary>Move accounts and remove groups so the chart fits the target levels.</summary>
    Levels = 0,
    /// <summary>Renumber every code in tree order, closing gaps.</summary>
    Recode = 1,
}

/// <summary>Target levels for a Level Migration; ignored by a recode.</summary>
public sealed record MigrationTarget(MigrationMode Mode, bool UseMainGroup, bool UseGroup, int MaxGroupDepth);

/// <param name="Token">Hand back to apply: the chart must not have changed and the preview must be under 30 minutes old.</param>
public sealed record MigrationPreview(
    MigrationTarget Target, string Token, DateTimeOffset GeneratedAt, DateTimeOffset ExpiresAt, IReadOnlyList<MigrationRow> Rows,
    IReadOnlyList<MigrationRow> RemovedGroups, int Affected, int Blocked);

/// <param name="Blocked">Why this row cannot be applied (a name taken at the new place…); null = fine.</param>
public sealed record MigrationRow(
    Guid Id, string Name, bool IsPostable, string OldCode, string NewCode, string OldParent, string NewParent, string? Blocked);

public sealed record ApplyMigrationCommand(MigrationTarget Target, string Token);

public sealed record AccountMasterItem(Guid Id, string Name, string? NameUr, string? Code, decimal? RatePkr, bool IsActive, int Accounts);

public sealed record SaveAccountMasterCommand(string Name, string? NameUr, string? Code, decimal? RatePkr, bool IsActive);

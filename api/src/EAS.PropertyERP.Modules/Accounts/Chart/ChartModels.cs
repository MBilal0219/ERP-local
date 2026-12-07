using EAS.PropertyERP.Core.Accounts;

namespace EAS.PropertyERP.Modules.Accounts.Chart;

/// <summary>Balance: signed, debit positive, including everything below a group. Visible branches only.</summary>
public sealed record ChartNode(
    Guid Id, Guid? ParentId, int Level, string Code, string Name, string? NameUr, string? Description, AccountNature Nature, AccountType Type,
    bool IsPostable, bool IsSystem, bool IsActive, bool IsFrozen, Guid? PartyId, decimal Balance);

/// <summary>An account to pick on a form.</summary>
public sealed record AccountOption(Guid Id, string Code, string Name, AccountType Type, AccountNature Nature, string Path, Guid? PartyId);

/// <param name="Type">Groups under a General group choose their kind (a customers head, a banks head…); otherwise inherited.</param>
/// <param name="OpeningBalance">Accounts only: debit positive, credit negative; posted against Opening balances (equity).</param>
public sealed record CreateAccountCommand(
    Guid ParentId, string Name, string? NameUr, string? Description, bool IsPostable, AccountType? Type = null,
    decimal OpeningBalance = 0, DateOnly? OpeningDate = null, Guid? BranchId = null);

/// <param name="Type">Changes a group's kind while nothing is under it; null keeps it.</param>
public sealed record UpdateAccountCommand(string Name, string? NameUr, string? Description, bool IsActive, bool IsFrozen, AccountType? Type = null);

/// <summary>A head a party's account can go under. IsDefault = the one Account mappings names for this party type.</summary>
public sealed record AccountHeadOption(Guid Id, string Code, string Name, string Path, bool IsDefault);

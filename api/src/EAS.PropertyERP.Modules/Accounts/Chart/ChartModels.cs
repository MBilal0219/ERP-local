using EAS.PropertyERP.Core.Accounts;

namespace EAS.PropertyERP.Modules.Accounts.Chart;

/// <summary>Balance: signed, debit positive, including everything below a group. Visible branches only.</summary>
public sealed record ChartNode(
    Guid Id, Guid? ParentId, int Level, string Code, string Name, string? NameUr, string? Description, AccountNature Nature, AccountType Type,
    bool IsPostable, bool IsSystem, bool IsActive, bool IsFrozen, Guid? PartyId, decimal Balance);

/// <summary>An account to pick on a form.</summary>
public sealed record AccountOption(Guid Id, string Code, string Name, AccountType Type, AccountNature Nature, string Path, Guid? PartyId);

public sealed record CreateAccountCommand(Guid ParentId, string Name, string? NameUr, string? Description, bool IsPostable);

public sealed record UpdateAccountCommand(string Name, string? NameUr, string? Description, bool IsActive, bool IsFrozen);

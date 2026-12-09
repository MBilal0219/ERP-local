using EAS.PropertyERP.Core.Accounts;

namespace EAS.PropertyERP.Modules.Accounts.Chart;

/// <summary>Balance: signed, debit positive, including everything below a group. Visible branches only.</summary>
/// <param name="Role">Category, Control, MainGroup, Group or Account (Account Control levels).</param>
/// <param name="Details">Accounts only: the sub account form options.</param>
public sealed record ChartNode(
    Guid Id, Guid? ParentId, int Level, string Code, string Name, string? NameUr, string? Description, AccountNature Nature, AccountType Type,
    bool IsPostable, bool IsSystem, bool IsActive, bool IsFrozen, Guid? PartyId, decimal Balance,
    AccountRole Role = AccountRole.Account, bool IsControl = false, DashboardBalanceType BalanceType = DashboardBalanceType.None, bool IsCoaItem = true,
    AccountDetails? Details = null);

/// <summary>
/// Sub account form options (Account Control): class, country, currency, extra details and sale persons (first = default).
/// Bank details (branch, account number, IBAN) are kept for bank accounts only.
/// </summary>
public sealed record AccountDetails(
    Guid? ClassId = null, Guid? CountryId = null, Guid? CurrencyId = null, string? ContactPerson = null, string? Phone = null, string? Ntn = null,
    string? Strn = null, string? Address = null, decimal? CreditLimit = null, decimal? SalePercent = null, IReadOnlyList<Guid>? SalePersonIds = null,
    string? BankBranch = null, string? BankAccountNo = null, string? Iban = null);

/// <summary>An account to pick on a form.</summary>
public sealed record AccountOption(Guid Id, string Code, string Name, AccountType Type, AccountNature Nature, string Path, Guid? PartyId);

/// <param name="Type">Groups under a General group choose their kind (a customers head, a banks head…); otherwise inherited.</param>
/// <param name="OpeningBalance">Accounts only: debit positive, credit negative; posted against Opening balances (equity).</param>
/// <param name="IsControl">Groups under a category: true = a control (head), false = a further category grouping. Null = a control.</param>
public sealed record CreateAccountCommand(
    Guid ParentId, string Name, string? NameUr, string? Description, bool IsPostable, AccountType? Type = null,
    decimal OpeningBalance = 0, DateOnly? OpeningDate = null, Guid? BranchId = null,
    bool? IsControl = null, DashboardBalanceType? BalanceType = null, bool IsCoaItem = true, AccountDetails? Details = null);

/// <param name="Type">Changes a group's kind while nothing is under it; null keeps it. Null on the other optional fields keeps them too.</param>
public sealed record UpdateAccountCommand(
    string Name, string? NameUr, string? Description, bool IsActive, bool IsFrozen, AccountType? Type = null,
    bool? IsControl = null, DashboardBalanceType? BalanceType = null, bool? IsCoaItem = null, AccountDetails? Details = null);

/// <summary>A head a party's account can go under. IsDefault = the one Account mappings names for this party type.</summary>
public sealed record AccountHeadOption(Guid Id, string Code, string Name, string Path, bool IsDefault);

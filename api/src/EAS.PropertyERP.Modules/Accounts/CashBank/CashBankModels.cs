using EAS.PropertyERP.Core.Accounts;

namespace EAS.PropertyERP.Modules.Accounts.CashBank;

/// <summary>A cash box or bank account (module 04). Balance: debit positive, for the branches the user sees.</summary>
/// <param name="DefaultFor">Branches whose cash vouchers start with this account.</param>
public sealed record CashBankAccount(
    Guid Id, string Code, string Name, AccountType Type, Guid HeadId, string HeadName, decimal Balance, bool IsActive, bool IsFrozen,
    string? BankBranch, string? BankAccountNo, string? Iban, IReadOnlyList<Guid> DefaultFor);

/// <summary>A head new cash boxes or bank accounts can be filed under (the sub account form opens on it).</summary>
public sealed record CashBankHead(Guid Id, string Code, string Name, AccountType Type);

/// <summary>A branch the user sees and the cash account its cash vouchers start with.</summary>
public sealed record BranchCash(Guid BranchId, string Name, bool IsHeadOffice, Guid? DefaultCashAccountId);

public sealed record CashBankOverview(IReadOnlyList<CashBankAccount> Accounts, IReadOnlyList<CashBankHead> Heads, IReadOnlyList<BranchCash> Branches);

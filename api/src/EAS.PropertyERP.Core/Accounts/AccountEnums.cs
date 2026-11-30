namespace EAS.PropertyERP.Core.Accounts;

/// <summary>The five level-1 categories. Assets and expenses grow on the debit side, the rest on the credit side.</summary>
public enum AccountNature { Asset = 1, Liability = 2, Equity = 3, Income = 4, Expense = 5 }

/// <summary>
/// What an account is used for. Screens and postings find accounts by type or mapping key, never by a fixed id.
/// A new account inherits the type of the group it is created under.
/// </summary>
public enum AccountType
{
    General = 0,
    Cash = 1, Bank = 2, ChequesInHand = 3, IssuedCheques = 4,
    Customer = 10, Vendor = 11, ScrapBuyer = 12, Contractor = 13, OtherParty = 14,
    EmployeePayable = 20, EmployeeAdvance = 21,
    Inventory = 30, FixedAsset = 31, Tax = 32, Loan = 33,
    Income = 40, CostOfSales = 41, Expense = 42, Equity = 43,
}

/// <summary>Who the party mainly is: decides the group its ledger account is created under.</summary>
public enum PartyType { Customer = 1, Vendor = 2, ScrapBuyer = 3, Contractor = 4, Employee = 5, Other = 6 }

/// <summary>Every role a party plays. One person = one account, whatever the roles.</summary>
[Flags]
public enum PartyRoles { None = 0, Customer = 1, Vendor = 2, ScrapBuyer = 4, Contractor = 8, Employee = 16, Other = 32 }

public enum FiscalYearStatus { Open = 1, Closed = 2 }

public enum FiscalPeriodStatus { Open = 1, Locked = 2 }

public enum JournalStatus { Posted = 1, Reversed = 2 }

/// <summary>Voucher type codes; each has its own number series per financial year. New modules add theirs here.</summary>
public static class VoucherTypes
{
    public const string Journal = "JV";
    public const string CashReceipt = "CRV";
    public const string CashPayment = "CPV";
    public const string BankReceipt = "BRV";
    public const string BankPayment = "BPV";
    /// <summary>Cash ↔ bank and bank ↔ bank transfers.</summary>
    public const string Contra = "CTV";
    public const string Opening = "OPN";

    /// <summary>Types a user can enter on the voucher screen. Others are only posted by their module's documents.</summary>
    public static readonly IReadOnlyList<string> Manual = [Journal, CashReceipt, CashPayment, BankReceipt, BankPayment, Contra, Opening];
}

/// <summary>Where an automatic voucher comes from (JournalEntry.SourceType).</summary>
public static class VoucherSources
{
    public const string PartyOpening = "PARTY_OPENING";
}

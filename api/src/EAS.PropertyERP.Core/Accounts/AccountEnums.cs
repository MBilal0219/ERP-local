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
    /// <summary>Cheque received: Dr Cheques in hand / Cr party.</summary>
    public const string ChequeReceived = "CQR";
    /// <summary>Cheque issued: Dr party / Cr Issued cheques.</summary>
    public const string ChequeIssued = "CQI";
    /// <summary>Opening stock, stock count gain / loss and branch transfers (module 07).</summary>
    public const string Stock = "STV";
    /// <summary>A posted purchase: Dr stock / Cr the vendor (module 08).</summary>
    public const string Purchase = "PUV";
    /// <summary>A posted GRN: Dr stock / Cr goods received, not billed (module 08).</summary>
    public const string GoodsReceived = "GRV";
    /// <summary>A posted purchase return (debit note): Dr the vendor / Cr stock, input tax and any price difference (module 08).</summary>
    public const string PurchaseReturn = "PRV";
    /// <summary>A posted sales invoice: Dr customer (or cash) / Cr sales, and Dr cost of goods sold / Cr stock (module 10).</summary>
    public const string Sale = "SIV";
    /// <summary>A posted sales return (credit note): Dr sales returns, output tax and stock / Cr the customer (or cash) and cost of goods sold.</summary>
    public const string SaleReturn = "SRV";

    /// <summary>Types a user can enter on the voucher screen. Others are only posted by their module's documents.</summary>
    public static readonly IReadOnlyList<string> Manual = [Journal, CashReceipt, CashPayment, BankReceipt, BankPayment, Contra, Opening];
}

/// <summary>Where an automatic voucher comes from (JournalEntry.SourceType).</summary>
public static class VoucherSources
{
    public const string PartyOpening = "PARTY_OPENING";
    public const string AccountOpening = "ACCOUNT_OPENING";
    /// <summary>Every step of a cheque (module 04); SourceId is the cheque.</summary>
    public const string Cheque = "CHEQUE";
    /// <summary>A stock document (module 07); SourceId is the document.</summary>
    public const string StockDocument = "STOCK_DOC";
    /// <summary>A purchase (module 08): its purchase voucher and the payment made with it; SourceId is the purchase.</summary>
    public const string Purchase = "PURCHASE";
    /// <summary>A sales invoice (module 10): its sale voucher and the receipt taken with it; SourceId is the invoice.</summary>
    public const string Sale = "SALE";
    /// <summary>A production order (module 09): its material issues and its finish; SourceId is the order.</summary>
    public const string Production = "PRODUCTION";
}

/// <summary>
/// Account heads: a group's type says which accounts it holds (customers, vendors, banks…). Groups under a General
/// group choose their type; deeper nodes inherit it. A party's account sits under a head of the party's kind.
/// </summary>
public static class AccountHeadTypes
{
    private static readonly Dictionary<AccountNature, AccountType[]> ByNature = new()
    {
        [AccountNature.Asset] =
        [
            AccountType.General, AccountType.Cash, AccountType.Bank, AccountType.ChequesInHand, AccountType.Customer, AccountType.ScrapBuyer,
            AccountType.OtherParty, AccountType.EmployeeAdvance, AccountType.Inventory, AccountType.FixedAsset, AccountType.Tax,
        ],
        [AccountNature.Liability] =
        [
            AccountType.General, AccountType.IssuedCheques, AccountType.Vendor, AccountType.Contractor, AccountType.EmployeePayable,
            AccountType.Tax, AccountType.Loan,
        ],
        [AccountNature.Equity] = [AccountType.General, AccountType.Equity],
        [AccountNature.Income] = [AccountType.General, AccountType.Income],
        [AccountNature.Expense] = [AccountType.General, AccountType.CostOfSales, AccountType.Expense],
    };

    /// <summary>Types a group of this category may have.</summary>
    public static IReadOnlyList<AccountType> AllowedFor(AccountNature nature) => ByNature[nature];

    /// <summary>The kind of head a party's ledger account goes under.</summary>
    /// <summary>Default dashboard side of a control of this kind: what customers owe, what is owed to vendors…</summary>
    public static DashboardBalanceType BalanceTypeOf(AccountType type) => type switch
    {
        AccountType.Customer or AccountType.ScrapBuyer or AccountType.OtherParty or AccountType.EmployeeAdvance => DashboardBalanceType.Receivable,
        AccountType.Vendor or AccountType.Contractor or AccountType.EmployeePayable => DashboardBalanceType.Payable,
        _ => DashboardBalanceType.None,
    };

    public static AccountType ForParty(PartyType type) => type switch
    {
        PartyType.Customer => AccountType.Customer,
        PartyType.Vendor => AccountType.Vendor,
        PartyType.ScrapBuyer => AccountType.ScrapBuyer,
        PartyType.Contractor => AccountType.Contractor,
        PartyType.Employee => AccountType.EmployeePayable,
        _ => AccountType.OtherParty,
    };
}

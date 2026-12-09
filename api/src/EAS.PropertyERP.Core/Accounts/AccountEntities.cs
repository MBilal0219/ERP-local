using EAS.PropertyERP.Core.Tenancy;

namespace EAS.PropertyERP.Core.Accounts;

/// <summary>
/// One node of the chart of accounts. Groups (IsPostable = false) only total; accounts (IsPostable = true) are the
/// leaves that receive postings. Level 1–5 is the standard shape; a group can be split further, down to MaxLevel.
/// </summary>
public class AccountNode : ITenantOwned
{
    /// <summary>Deepest level an account can sit on.</summary>
    public const int MaxLevel = 8;
    /// <summary>Accounts start below level 3, so every account is under a category, a class and a main group.</summary>
    public const int MinPostableLevel = 4;

    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid? ParentId { get; set; }
    public int Level { get; set; }
    /// <summary>
    /// Flex code (eas-accounts' AccFlexCode): digits only, the parent's code plus this node's own three digits,
    /// e.g. 1 · 1001 · 1001003 · 1001003002 · 1001003002007. Unique per tenant; its prefix is always the parent.
    /// </summary>
    public string Code { get; set; } = default!;
    public string Name { get; set; } = default!;
    public string? NameUr { get; set; }
    public string? Description { get; set; }
    public AccountNature Nature { get; set; }
    public AccountType Type { get; set; }
    public bool IsPostable { get; set; }
    /// <summary>Seeded by the template: can be renamed, never moved or deleted.</summary>
    public bool IsSystem { get; set; }
    /// <summary>Template key, so re-seeding finds a node again after it was renamed.</summary>
    public string? SystemKey { get; set; }
    /// <summary>Inactive: hidden from pickers and refused by postings.</summary>
    public bool IsActive { get; set; } = true;
    /// <summary>Frozen: visible, but refused by postings (e.g. a disputed party).</summary>
    public bool IsFrozen { get; set; }
    public Guid? PartyId { get; set; }
    /// <summary>A control (head): the group accounts of one kind are filed under, e.g. Customers. Above it are categories, below it main groups and groups.</summary>
    public bool IsControl { get; set; }
    /// <summary>Controls only: whether the dashboard counts its balance as receivable or payable.</summary>
    public DashboardBalanceType BalanceType { get; set; }
    /// <summary>Groups only: false keeps the group out of the printed chart of accounts (it still totals).</summary>
    public bool IsCoaItem { get; set; } = true;

    // Sub account form options (Account Control): used when the company switches them on.
    public Guid? ClassId { get; set; }
    public Guid? CountryId { get; set; }
    public Guid? CurrencyId { get; set; }
    public string? ContactPerson { get; set; }
    public string? Phone { get; set; }
    public string? Ntn { get; set; }
    public string? Strn { get; set; }
    public string? Address { get; set; }
    public decimal? CreditLimit { get; set; }
    /// <summary>Sale person's commission on this account's sales, in percent.</summary>
    public decimal? SalePercent { get; set; }

    // Bank accounts only (module 04): where the account is kept. The bank's name is the account's own name.
    public string? BankBranch { get; set; }
    public string? BankAccountNo { get; set; }
    /// <summary>Stored without spaces, upper case (PK36SCBL0000001123456702).</summary>
    public string? Iban { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
}

/// <summary>Which account or group a posting uses for a purpose, e.g. SALES_INCOME. Key list: <see cref="AccountMappingKeys"/>.</summary>
public class AccountMapping : ITenantOwned
{
    public Guid TenantId { get; set; }
    public string Key { get; set; } = default!;
    public Guid AccountId { get; set; }
}

/// <summary>Customer, vendor, employee, scrap buyer, contractor. Its ledger account is created with it.</summary>
public class Party : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    /// <summary>Null = known to every branch.</summary>
    public Guid? BranchId { get; set; }
    public string Code { get; set; } = default!;
    public PartyType Type { get; set; }
    public PartyRoles Roles { get; set; }
    public string Name { get; set; } = default!;
    public string? NameUr { get; set; }
    public string? ContactPerson { get; set; }
    public string? Phone { get; set; }
    public string? WhatsApp { get; set; }
    public string? Email { get; set; }
    public string? Cnic { get; set; }
    public string? Ntn { get; set; }
    public string? Strn { get; set; }
    public string? Address { get; set; }
    public string? City { get; set; }
    public decimal? CreditLimit { get; set; }
    public int? CreditDays { get; set; }
    public string? Notes { get; set; }
    public Guid LedgerAccountId { get; set; }
    /// <summary>Employees only: advances given (an asset), next to the salary payable ledger.</summary>
    public Guid? AdvanceAccountId { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
}

public class FiscalYear : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Name { get; set; } = default!;
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public FiscalYearStatus Status { get; set; } = FiscalYearStatus.Open;
}

/// <summary>One month of a financial year.</summary>
public class FiscalPeriod : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid FiscalYearId { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public FiscalPeriodStatus Status { get; set; } = FiscalPeriodStatus.Open;
}

/// <summary>Voucher header. Immutable once posted; a mistake is fixed by a reversing voucher.</summary>
public class JournalEntry : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid BranchId { get; set; }
    public Guid FiscalYearId { get; set; }
    public string VoucherType { get; set; } = default!;
    public int Number { get; set; }
    /// <summary>e.g. CRV-2627-00042.</summary>
    public string VoucherNo { get; set; } = default!;
    public DateOnly EntryDate { get; set; }
    public string? Narration { get; set; }
    /// <summary>The user's own reference (bill no, slip no).</summary>
    public string? Reference { get; set; }
    public string? SourceType { get; set; }
    public Guid? SourceId { get; set; }
    public JournalStatus Status { get; set; } = JournalStatus.Posted;
    public Guid? ReversalOfId { get; set; }
    public Guid? ReversedById { get; set; }
    public string? ReversalReason { get; set; }
    /// <summary>Total debit = total credit.</summary>
    public decimal Amount { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
    public List<JournalLine> Lines { get; set; } = [];
}

/// <summary>One debit or credit. Never updated or deleted (database trigger). Branch and date are copied from the header.</summary>
public class JournalLine : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid JournalEntryId { get; set; }
    public int LineNo { get; set; }
    public Guid BranchId { get; set; }
    public DateOnly EntryDate { get; set; }
    public Guid AccountId { get; set; }
    public Guid? PartyId { get; set; }
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    public string? Narration { get; set; }
}

/// <summary>Legacy: voucher counters from before the series engine. Read once, when a voucher type gets its default series; never written now.</summary>
public class VoucherSequence : ITenantOwned
{
    public Guid TenantId { get; set; }
    public string VoucherType { get; set; } = default!;
    public Guid FiscalYearId { get; set; }
    public int LastNumber { get; set; }
}

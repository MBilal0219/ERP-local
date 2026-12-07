using EAS.PropertyERP.Core.Tenancy;

namespace EAS.PropertyERP.Core.Accounts;

/// <summary>Where a control's balance shows on the dashboard.</summary>
public enum DashboardBalanceType
{
    None = 0,
    Receivable = 1,
    Payable = 2,
}

/// <summary>
/// The level a node plays in the chart: Category › Control › Main group › Group (subgroups) › Account. Levels 1–2 of the
/// tree and the general groups above a control are categories; the rest follows from the nearest control.
/// </summary>
public enum AccountRole
{
    Category = 1,
    Control = 2,
    MainGroup = 3,
    Group = 4,
    Account = 5,
}

/// <summary>
/// Account Control (one row per company): which levels the chart uses and the options of the sub account form. No row
/// = the defaults, with control OFF (the chart behaves as before: any group can hold accounts).
/// </summary>
public class AccountControlSettings : ITenantOwned
{
    public const int MaxGroupDepthLimit = 10;

    public Guid TenantId { get; set; }
    /// <summary>OFF = legacy behaviour: the level rules are only reported (audits), never enforced.</summary>
    public bool IsActive { get; set; }
    public bool UseMainGroup { get; set; } = true;
    public bool UseGroup { get; set; } = true;
    /// <summary>How many group levels (group, subgroup, …) may sit under a main group: 1–10.</summary>
    public int MaxGroupDepth { get; set; } = 3;
    /// <summary>An account goes under the deepest enabled level only (no account directly under a main group when groups are on).</summary>
    public bool RequireAllEnabledLevels { get; set; }
    public bool AllowDirectAccountUnderControl { get; set; } = true;

    public bool UseAccountClass { get; set; }
    public bool ShowExtraDetails { get; set; }
    public bool UseCountry { get; set; }
    public bool UseCurrency { get; set; }
    /// <summary>What the form calls a sale person (Consignee, Broker…). Null = "Sale person".</summary>
    public string? SalePersonLabel { get; set; }
    public bool MultiSalePerson { get; set; }
    /// <summary>Controls whose accounts can be picked as sale persons, comma separated. Empty = no sale person field.</summary>
    public string? SalePersonControlIds { get; set; }

    public bool DayBookPrintBalance { get; set; }

    public DateTimeOffset? UpdatedAt { get; set; }
    public Guid? UpdatedByUserId { get; set; }

    public IReadOnlyList<Guid> SalePersonControls =>
        (SalePersonControlIds ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Guid.Parse).ToList();
}

/// <summary>A company's own account type (Knitting, Weaving…), to file and report sub accounts by.</summary>
public class AccountClass : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Name { get; set; } = default!;
    public string? NameUr { get; set; }
    public bool IsActive { get; set; } = true;
}

public class Country : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Name { get; set; } = default!;
    public string? Code { get; set; }
    public bool IsActive { get; set; } = true;
}

public class Currency : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    /// <summary>USD, AED…</summary>
    public string Code { get; set; } = default!;
    public string Name { get; set; } = default!;
    /// <summary>Current rate: PKR for one unit.</summary>
    public decimal RatePkr { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>A sale person (another account, e.g. a broker) linked to an account. Position 0 is the default one.</summary>
public class AccountSalePerson : ITenantOwned
{
    public Guid TenantId { get; set; }
    public Guid AccountId { get; set; }
    public Guid SalePersonAccountId { get; set; }
    public int Position { get; set; }
}

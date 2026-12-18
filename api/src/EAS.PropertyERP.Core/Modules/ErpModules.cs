namespace EAS.PropertyERP.Core.Modules;

/// <summary>One switchable part of the ERP. DependsOn lists direct dependencies only.</summary>
/// <param name="IsAvailable">False = planned: shown as "coming soon", cannot be switched on yet.</param>
public sealed record ErpModuleDefinition(
    string Code, string Name, string Description, IReadOnlyList<string> DependsOn, bool IsAvailable);

/// <summary>
/// The module catalog (ERP module 02 §1). The super admin switches modules on per tenant; permissions, menu items and
/// API routes of a module that is off do not exist for that tenant. Code is the key everywhere — never rename one.
/// </summary>
public static class ErpModules
{
    public const string Accounts = "ACCOUNTS";
    public const string CashBank = "CASH_BANK";
    public const string Products = "PRODUCTS";
    public const string Stock = "STOCK";
    public const string Purchasing = "PURCHASING";
    public const string Production = "PRODUCTION";
    public const string Sales = "SALES";
    public const string Returns = "RETURNS";
    public const string Scrap = "SCRAP";
    public const string Expenses = "EXPENSES";
    public const string Payroll = "PAYROLL";
    public const string Reports = "REPORTS";
    public const string Property = "PROPERTY";
    /// <summary>ERP module 02b: the company arranges its own sidebar and the sidebar of each role.</summary>
    public const string SidebarDesign = "SIDEBAR_DESIGN";

    /// <summary>Catalog order = order on screen; every module comes after the ones it depends on.</summary>
    public static IReadOnlyList<ErpModuleDefinition> All { get; } =
    [
        new(Accounts, "Accounts", "Chart of accounts, parties, vouchers, ledgers and financial statements", [], true),
        new(CashBank, "Cash, banks and cheques", "Cash boxes, bank accounts and the cheque register", [Accounts], false),
        new(Products, "Products and units", "Products, variants, units of measure and packing", [], true),
        new(Stock, "Stock", "Batches, stores and the stock ledger", [Products, Accounts], true),
        new(Purchasing, "Purchasing", "Purchase orders, goods received and vendor bills", [Stock], true),   // cash & bank lives in Accounts today
        new(Production, "Production and costing", "Lathe work, job cards and piece cost", [Stock], false),
        new(Sales, "Sales", "Sale invoices and customer receipts", [Stock], true),   // cash & bank lives in Accounts today
        new(Returns, "Returns", "Sale and purchase returns", [Sales, Purchasing], false),
        new(Scrap, "Scrap sales", "Brass sand and scrap sold by weight", [Stock], false),
        new(Expenses, "Expenses", "Daily expenses and bills", [CashBank], false),
        new(Payroll, "Payroll", "Attendance, wages, advances and salaries", [Accounts], false),
        new(Reports, "Reports", "Business reports across modules", [Accounts], false),
        new(Property, "Property", "Plazas, shops and units", [], true),
        new(SidebarDesign, "Sidebar design", "The company arranges its own sidebar and one for each role", [], true),
    ];

    private static readonly Dictionary<string, ErpModuleDefinition> ByCode = All.ToDictionary(m => m.Code);

    public static ErpModuleDefinition? Find(string code) => ByCode.GetValueOrDefault(code);

    /// <summary>The module and everything it needs, dependencies first.</summary>
    public static IReadOnlyList<string> WithDependencies(string code)
    {
        var ordered = new List<string>();
        void Visit(string c)
        {
            if (ordered.Contains(c)) return;
            foreach (var d in ByCode[c].DependsOn) Visit(d);
            ordered.Add(c);
        }
        Visit(code);
        return ordered;
    }

    /// <summary>
    /// The available modules a tenant should get switched on, given its switch rows (code → enabled). onlyUndecided:
    /// only modules it has never had a switch for, and never one that needs a module switched off by hand.
    /// </summary>
    public static IReadOnlyList<string> ToSwitchOn(IReadOnlyDictionary<string, bool> rows, bool onlyUndecided) =>
        All.Where(m => !rows.GetValueOrDefault(m.Code))
            .Where(m => WithDependencies(m.Code).All(c => ByCode[c].IsAvailable))
            .Where(m => !onlyUndecided || WithDependencies(m.Code).All(c => rows.GetValueOrDefault(c, true)))
            .Select(m => m.Code).ToList();

    /// <summary>Every module that needs this one, directly or through another module.</summary>
    public static IReadOnlyList<string> DependentsOf(string code) =>
        All.Where(m => m.Code != code && WithDependencies(m.Code).Contains(code)).Select(m => m.Code).ToList();
}

/// <summary>Which modules a tenant has. Global table (written by the platform only), PK (TenantId, ModuleCode).</summary>
public class TenantModule
{
    public Guid TenantId { get; set; }
    public string ModuleCode { get; set; } = default!;
    public bool IsEnabled { get; set; }
    public DateTimeOffset ChangedAt { get; set; }
    public Guid ChangedByUserId { get; set; }
}

/// <summary>Enabled modules of a tenant (cached; invalidated by every switch).</summary>
public interface ITenantModules
{
    Task<IReadOnlySet<string>> EnabledAsync(Guid tenantId, CancellationToken ct = default);
    Task<bool> IsEnabledAsync(Guid tenantId, string moduleCode, CancellationToken ct = default);
    void Invalidate(Guid tenantId);
}

/// <summary>
/// Runs when a module is switched on for a tenant, inside the same transaction and in that tenant's context
/// (e.g. ACCOUNTS seeds the chart of accounts). Must be idempotent: a module can be switched off and on again.
/// </summary>
public interface IModuleActivationHandler
{
    string ModuleCode { get; }
    Task OnEnabledAsync(Guid tenantId, Guid actorUserId, CancellationToken ct);
}

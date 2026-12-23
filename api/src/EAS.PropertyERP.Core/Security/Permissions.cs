using EAS.PropertyERP.Core.Modules;

namespace EAS.PropertyERP.Core.Security;

/// <param name="ErpModule">The module it belongs to (ErpModules code): granted only while that module is on. Null = always available.</param>
public sealed record PermissionDefinition(string Code, string Module, string Description, string? ErpModule = null)
{
    public string Action => Code[(Code.IndexOf('.') + 1)..];
}

/// <summary>
/// Permission catalog (M03 §4). Convention "{Module}.{Action}"; actions: View, Create, Edit, Delete, Manage, Post, Approve, Export.
/// Code checks permissions, never role names. New modules append here; startup sync writes the catalog to the
/// Permissions table and backfills the Admin/Viewer system roles of every tenant with the NEW codes only.
/// </summary>
public static class Permissions
{
    public static class Users
    {
        public const string View = "Users.View";
        public const string Manage = "Users.Manage";
    }

    public static class Roles
    {
        public const string View = "Roles.View";
        public const string Manage = "Roles.Manage";
    }

    public static class Branches
    {
        public const string View = "Branches.View";
        public const string Manage = "Branches.Manage";
        /// <summary>Special right: reach every branch without being assigned to it.</summary>
        public const string ViewAll = "Branches.ViewAll";
    }

    public static class Accounts
    {
        public const string View = "Accounts.View";
        public const string Manage = "Accounts.Manage";
    }

    public static class Parties
    {
        public const string View = "Parties.View";
        public const string Manage = "Parties.Manage";
    }

    public static class Vouchers
    {
        public const string View = "Vouchers.View";
        public const string Create = "Vouchers.Create";
        public const string Reverse = "Vouchers.Reverse";
    }

    public static class AccountReports
    {
        public const string View = "AccountReports.View";
    }

    public static class Periods
    {
        public const string Manage = "Periods.Manage";
        /// <summary>Special right: post into a locked month.</summary>
        public const string PostToLocked = "Periods.PostToLocked";
    }

    public static class Products
    {
        public const string View = "Products.View";
        public const string Manage = "Products.Manage";
    }

    /// <summary>Module 06b: barcodes, QR codes and labels (part of Products).</summary>
    public static class Barcodes
    {
        public const string View = "Barcodes.View";
        public const string Print = "Barcodes.Print";
        public const string Manage = "Barcodes.Manage";
    }

    public static class Stock
    {
        public const string View = "Stock.View";
        /// <summary>Stores of a branch.</summary>
        public const string Manage = "Stock.Manage";
        /// <summary>Opening stock, transfers and stock counts.</summary>
        public const string Post = "Stock.Post";
    }

    public static class Purchases
    {
        public const string View = "Purchases.View";
        /// <summary>Create, edit and delete draft purchases.</summary>
        public const string Manage = "Purchases.Manage";
        /// <summary>Post a purchase (stock in, vendor credited) and cancel a posted one.</summary>
        public const string Post = "Purchases.Post";
    }

    public static class Production
    {
        public const string View = "Production.View";
        /// <summary>Plan production orders, and edit or delete them before material is issued.</summary>
        public const string Manage = "Production.Manage";
        /// <summary>Issue material, finish an order (goods in at actual cost) and cancel one.</summary>
        public const string Post = "Production.Post";
    }

    public static class Sales
    {
        public const string View = "Sales.View";
        /// <summary>Create, edit and delete draft invoices.</summary>
        public const string Manage = "Sales.Manage";
        /// <summary>Post an invoice (stock out, customer debited) and cancel a posted one.</summary>
        public const string Post = "Sales.Post";
    }

    public static class Menu
    {
        /// <summary>ERP module 02b: arrange the company sidebar and the sidebar of each role.</summary>
        public const string Design = "Menu.Design";
    }

    public static class Settings
    {
        public const string Manage = "Settings.Manage";
    }

    public static class Audit
    {
        public const string View = "Audit.View";
    }

    public static IReadOnlyList<PermissionDefinition> All { get; } =
    [
        new(Users.View, "Users", "See the users of this organization"),
        new(Users.Manage, "Users", "Invite users, change their roles, deactivate and reactivate them"),
        new(Roles.View, "Roles", "See roles and their permissions"),
        new(Roles.Manage, "Roles", "Create, edit and delete roles"),
        new(Branches.View, "Branches", "See the branches of this organization"),
        new(Branches.Manage, "Branches", "Create, edit and close branches"),
        new(Branches.ViewAll, "Branches", "Work in every branch without being assigned to it"),
        new(Accounts.View, "Accounts", "See the chart of accounts, mappings and financial years", ErpModules.Accounts),
        new(Accounts.Manage, "Accounts", "Add, rename, move and deactivate accounts; change account mappings", ErpModules.Accounts),
        new(Parties.View, "Parties", "See customers, vendors, employees and their balances", ErpModules.Accounts),
        new(Parties.Manage, "Parties", "Create, edit and delete customers, vendors, employees and other parties", ErpModules.Accounts),
        new(Vouchers.View, "Vouchers", "See vouchers", ErpModules.Accounts),
        new(Vouchers.Create, "Vouchers", "Post receipts, payments, transfers, journal and opening vouchers", ErpModules.Accounts),
        new(Vouchers.Reverse, "Vouchers", "Reverse a posted voucher", ErpModules.Accounts),
        new(AccountReports.View, "AccountReports", "See ledgers, trial balance, profit and loss and balance sheet", ErpModules.Accounts),
        new(Periods.Manage, "Periods", "Add financial years, lock months and close years", ErpModules.Accounts),
        new(Periods.PostToLocked, "Periods", "Post into a locked month", ErpModules.Accounts),
        new(Products.View, "Products", "See products, units of measure and packings", ErpModules.Products),
        new(Products.Manage, "Products", "Create and edit products, units of measure and packings", ErpModules.Products),
        new(Barcodes.View, "Barcodes", "See the codes of products and what a scanned code is", ErpModules.Products),
        new(Barcodes.Print, "Barcodes", "Print labels and stickers with barcodes and QR codes", ErpModules.Products),
        new(Barcodes.Manage, "Barcodes", "Change barcode rules, label templates and printers; add and switch off codes", ErpModules.Products),
        new(Stock.View, "Stock", "See stores, stock, batches and the stock ledger", ErpModules.Stock),
        new(Stock.Manage, "Stock", "Create, edit and close stores", ErpModules.Stock),
        new(Stock.Post, "Stock", "Post opening stock, stock transfers and stock counts", ErpModules.Stock),
        new(Purchases.View, "Purchasing", "See purchases, vendor bills and payables", ErpModules.Purchasing),
        new(Purchases.Manage, "Purchasing", "Enter and edit draft purchases", ErpModules.Purchasing),
        new(Purchases.Post, "Purchasing", "Post purchases into stock and cancel posted ones", ErpModules.Purchasing),
        new(Production.View, "Production", "See production orders, materials used and cost per piece", ErpModules.Production),
        new(Production.Manage, "Production", "Plan production orders and change them before material is issued", ErpModules.Production),
        new(Production.Post, "Production", "Issue material, receive finished goods and cancel orders", ErpModules.Production),
        new(Sales.View, "Sales", "See sales invoices, customers' bills and receivables", ErpModules.Sales),
        new(Sales.Manage, "Sales", "Enter and edit draft sales invoices", ErpModules.Sales),
        new(Sales.Post, "Sales", "Post sales invoices out of stock and cancel posted ones", ErpModules.Sales),
        new(Menu.Design, "Menu", "Arrange the sidebar for the company and for each role", ErpModules.SidebarDesign),
        new(Settings.Manage, "Settings", "Change organization settings"),
        new(Audit.View, "Audit", "See the audit log"),
    ];

    private static readonly Dictionary<string, PermissionDefinition> ByCode = All.ToDictionary(p => p.Code);

    public static PermissionDefinition? Find(string code) => ByCode.GetValueOrDefault(code);
    public static bool Exists(string code) => ByCode.ContainsKey(code);

    /// <summary>False while the permission's module is off: nobody holds it, not even the owner (ERP module 02 §2).</summary>
    public static bool IsAvailable(string code, IReadOnlySet<string> enabledModules) =>
        Find(code) is { } p && (p.ErpModule is null || enabledModules.Contains(p.ErpModule));

    /// <summary>System role defaults (M03 §4): Admin = everything in the catalog, Viewer = every *.View.</summary>
    public static IEnumerable<string> AdminDefaults => All.Select(p => p.Code);
    public static IEnumerable<string> ViewerDefaults => All.Where(p => p.Action == "View").Select(p => p.Code);
}

/// <summary>Server-side permission resolution (never from the JWT). Cached, invalidated on role/membership change.</summary>
public interface IPermissionService
{
    Task<IReadOnlySet<string>> GetAsync(Guid tenantId, Guid userId, CancellationToken ct = default);
    Task<bool> HasAsync(Guid tenantId, Guid userId, string permission, CancellationToken ct = default);
    void InvalidateUser(Guid tenantId, Guid userId);
    void InvalidateTenant(Guid tenantId);
}

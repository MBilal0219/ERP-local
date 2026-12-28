using EAS.PropertyERP.Core.Security;

namespace EAS.PropertyERP.Core.Navigation;

/// <summary>
/// One screen of the tenant app (ERP module 02b). <paramref name="Permission"/> shows it in the sidebar and opens its
/// route (null = everyone signed in); <paramref name="Operations"/> are the permissions of the actions on the page, used
/// to draw the access matrix as module → page → operations. <paramref name="Key"/> is stored in saved layouts: never rename one.
/// </summary>
public sealed record MenuPage(
    string Key, string Label, string Icon, string Route, string? Permission, IReadOnlyList<string> Operations,
    bool Exact = false, string? Action = null);

/// <summary>
/// The page catalog: every page a company sidebar can hold. A new screen adds one line here and places it in
/// <see cref="DefaultLayout"/>. Labels are sentence case and plural for lists; a page does not repeat its section's name.
/// </summary>
public static class MenuCatalog
{
    /// <summary>A page sits in a section (level 1) or in a folder (level 2); a folder sits in a section only.</summary>
    public const int MaxMenuDepth = 2;

    /// <summary>Label of the section that collects pages a user may open but the layout does not place.</summary>
    public const string OtherPagesLabel = "Other pages";

    private static MenuPage P(string key, string label, string icon, string route, string? permission, params string[] operations) =>
        new(key, label, icon, route, permission, operations);

    public static IReadOnlyList<MenuPage> Pages { get; } =
    [
        new("dashboard", "Dashboard", "lucideLayoutDashboard", "/app", null, [], Exact: true),

        P("purchasing.orders", "Purchase orders", "lucideClipboardPen", "/app/purchasing/orders", Permissions.Purchases.View, Permissions.Purchases.Manage),
        P("purchasing.grns", "Goods received (GRN)", "lucideTruck", "/app/purchasing/grns", Permissions.Purchases.View,
            Permissions.Purchases.Manage, Permissions.Purchases.Post),
        P("purchasing.bills", "Purchase bills", "lucideScrollText", "/app/purchasing/bills", Permissions.Purchases.View,
            Permissions.Purchases.Manage, Permissions.Purchases.Post),
        P("purchasing.purchases", "Purchases", "lucideShoppingCart", "/app/purchasing/purchases", Permissions.Purchases.View,
            Permissions.Purchases.Manage, Permissions.Purchases.Post),
        P("purchasing.payables", "Payables", "lucideHandCoins", "/app/purchasing/payables", Permissions.Purchases.View),

        P("stock.on-hand", "Stock on hand", "lucideBoxes", "/app/stock/on-hand", Permissions.Stock.View),
        P("stock.documents", "Stock documents", "lucideClipboardList", "/app/stock/documents", Permissions.Stock.View,
            Permissions.Stock.Post),
        P("products.items", "Products", "lucidePackage", "/app/products/items", Permissions.Products.View, Permissions.Products.Manage),
        P("products.catalog", "Categories & families", "lucideShapes", "/app/products/catalog", Permissions.Products.View,
            Permissions.Products.Manage),
        P("products.variants", "Colours & sizes", "lucidePalette", "/app/products/variants", Permissions.Products.View,
            Permissions.Products.Manage),
        P("products.print-labels", "Print labels", "lucidePrinter", "/app/products/print-labels", Permissions.Barcodes.Print),
        P("products.barcodes", "Barcode settings", "lucideBarcode", "/app/products/barcodes", Permissions.Barcodes.View,
            Permissions.Barcodes.Manage, Permissions.Settings.Manage),
        P("products.units", "Units of measure", "lucideRuler", "/app/products/units", Permissions.Products.View, Permissions.Products.Manage),
        P("products.measurements", "Measurement designer", "lucideSlidersHorizontal", "/app/products/measurements", Permissions.Products.View,
            Permissions.Products.Manage),
        P("products.settings", "Inventory control", "lucideClipboardCheck", "/app/products/settings", Permissions.Products.View, Permissions.Settings.Manage),
        P("products.form-designer", "Form designer", "lucideFileSpreadsheet", "/app/products/form-designer", Permissions.Products.View, Permissions.Settings.Manage),
        P("stock.expiry", "Batch expiry", "lucideCalendarClock", "/app/stock/expiry", Permissions.Stock.View),
        P("stock.stores", "Stores", "lucideWarehouse", "/app/stock/stores", Permissions.Stock.View, Permissions.Stock.Manage),

        P("production.orders", "Production orders", "lucideFactory", "/app/production/orders", Permissions.Production.View,
            Permissions.Production.Manage, Permissions.Production.Post),
        P("sales.invoices", "Sales invoices", "lucideReceipt", "/app/sales/invoices", Permissions.Sales.View,
            Permissions.Sales.Manage, Permissions.Sales.Post),
        P("sales.receivables", "Receivables", "lucideCoins", "/app/sales/receivables", Permissions.Sales.View),
        P("sales.price-policy", "Price policy", "lucideHandshake", "/app/sales/price-policy", Permissions.Sales.View, Permissions.Settings.Manage),
        P("sales.settings", "Sales rules", "lucideListChecks", "/app/sales/settings", Permissions.Sales.View, Permissions.Settings.Manage),

        P("accounts.chart", "Account tree", "lucideListTree", "/app/accounts/chart", Permissions.Accounts.View, Permissions.Accounts.Manage),
        P("accounts.heads", "Account heads", "lucideFolderTree", "/app/accounts/chart/heads", Permissions.Accounts.View,
            Permissions.Accounts.Manage),
        P("accounts.sub-accounts", "Sub accounts", "lucideFileText", "/app/accounts/chart/sub-accounts", Permissions.Accounts.View,
            Permissions.Accounts.Manage),
        P("accounts.parties", "Parties", "lucideContact", "/app/accounts/chart/parties", Permissions.Parties.View, Permissions.Parties.Manage),
        P("accounts.vouchers", "Vouchers", "lucideReceiptText", "/app/accounts/transactions/vouchers", Permissions.Vouchers.View,
            Permissions.Vouchers.Create, Permissions.Vouchers.Reverse, Permissions.Periods.PostToLocked),
        P("accounts.ledger", "Ledger", "lucideBookText", "/app/accounts/transactions/ledger", Permissions.AccountReports.View),
        P("accounts.cash-bank", "Cash & bank accounts", "lucideLandmark", "/app/accounts/cash-bank", Permissions.Accounts.View,
            Permissions.Accounts.Manage),
        P("accounts.cheques", "Cheques", "lucideWallet", "/app/accounts/cash-bank/cheques", Permissions.Vouchers.View,
            Permissions.Vouchers.Create),
        P("accounts.cash-bank-book", "Cash & bank book", "lucideBookOpen", "/app/accounts/cash-bank/book", Permissions.AccountReports.View),
        P("accounts.trial-balance", "Trial balance", "lucideScale", "/app/accounts/reports/trial-balance", Permissions.AccountReports.View),
        P("accounts.profit-and-loss", "Profit and loss", "lucideTrendingUp", "/app/accounts/reports/profit-and-loss",
            Permissions.AccountReports.View),
        P("accounts.balance-sheet", "Balance sheet", "lucideSheet", "/app/accounts/reports/balance-sheet", Permissions.AccountReports.View),
        P("accounts.financial-years", "Financial years", "lucideCalendarRange", "/app/accounts/setup/financial-years",
            Permissions.Accounts.View, Permissions.Periods.Manage),
        P("accounts.types-currencies", "Types & currencies", "lucideTags", "/app/accounts/setup/types-currencies",
            Permissions.Accounts.View, Permissions.Accounts.Manage),
        P("accounts.levels", "Hierarchy levels", "lucideLayers", "/app/accounts/setup/levels", Permissions.Accounts.View,
            Permissions.Accounts.Manage),
        P("accounts.designer", "Structure designer", "lucideNetwork", "/app/accounts/setup/designer", Permissions.Accounts.View,
            Permissions.Accounts.Manage),
        P("accounts.control", "Account control", "lucideLock", "/app/accounts/setup/control", Permissions.Accounts.View,
            Permissions.Accounts.Manage),
        P("accounts.mappings", "Account mappings", "lucideWaypoints", "/app/accounts/setup/mappings", Permissions.Accounts.View,
            Permissions.Accounts.Manage),
        P("accounts.tax", "Sales tax", "lucidePercent", "/app/accounts/setup/tax", Permissions.Accounts.View, Permissions.Accounts.Manage),

        // Every signed-in user: the page lists only the settings their permissions open (and their own ones).
        new("admin.settings", "Settings", "lucideSettings", "/app/settings", null, [], Exact: true),
        P("admin.users", "Users", "lucideUsers", "/app/settings/users", Permissions.Users.View, Permissions.Users.Manage),
        P("admin.roles", "Roles", "lucideShieldCheck", "/app/settings/roles", Permissions.Roles.View, Permissions.Roles.Manage),
        P("admin.branches", "Branches", "lucideMapPinned", "/app/settings/branches", Permissions.Branches.View,
            Permissions.Branches.Manage, Permissions.Branches.ViewAll),
        P("admin.numbering", "Series setup", "lucideHash", "/app/settings/numbering", Permissions.Settings.Manage),
        P("admin.print", "Reports & print", "lucidePrinter", "/app/settings/print", Permissions.Settings.Manage),
        P("admin.audit", "Audit log", "lucideHistory", "/app/settings/audit", Permissions.Audit.View),
        P("admin.sidebar", "Sidebar design", "lucidePanelLeft", "/app/settings/sidebar", Permissions.Menu.Design),
    ];

    private static readonly Dictionary<string, MenuPage> ByKey = Pages.ToDictionary(p => p.Key);

    public static MenuPage? Find(string key) => ByKey.GetValueOrDefault(key);

    private static MenuLayoutNode Page(string key) => MenuLayoutNode.ForPage(key);

    private static MenuLayoutNode Folder(string id, string label, string icon, params string[] keys) =>
        MenuLayoutNode.ForFolder(id, label, icon, keys.Select(Page).ToList());

    /// <summary>
    /// What a company gets until a layout is designed for it: one section per ERP module in the order the work flows
    /// (buy → hold stock → sell → money → admin). A section with up to six pages lists them directly; Accounts groups
    /// them into folders.
    /// </summary>
    public static MenuLayout DefaultLayout { get; } = new(
    [
        new("overview", "Overview", [Page("dashboard")]),
        // Order → receive → bill; Purchases is goods and bill on one screen, for a shop that needs no order.
        new("purchasing", "Purchasing",
            [Page("purchasing.orders"), Page("purchasing.grns"), Page("purchasing.bills"), Page("purchasing.purchases"), Page("purchasing.payables")]),
        new("inventory", "Inventory",
        [
            Page("stock.on-hand"), Page("stock.documents"), Page("products.items"), Page("products.print-labels"),
            // How products are described, in the order a new company sets them up.
            Folder("inventory-setup", "Product setup", "lucideTags",
                "products.units", "products.measurements", "products.catalog", "products.variants", "products.barcodes", "stock.stores"),
            // The company's switches over the item form.
            Folder("inventory-controls", "Inventory controls", "lucideFolder", "products.settings", "products.form-designer", "stock.expiry"),
        ]),
        new("production", "Production", [Page("production.orders")]),
        new("sales", "Sales", [Page("sales.invoices"), Page("sales.receivables"), Page("sales.price-policy"), Page("sales.settings")]),
        new("accounts", "Accounts",
        [
            Folder("accounts-chart", "Chart of accounts", "lucideListTree",
                "accounts.chart", "accounts.heads", "accounts.sub-accounts", "accounts.parties"),
            Folder("accounts-transactions", "Transactions", "lucideReceiptText", "accounts.vouchers", "accounts.ledger"),
            Folder("accounts-cash-bank", "Cash & bank", "lucideLandmark",
                "accounts.cash-bank", "accounts.cheques", "accounts.cash-bank-book"),
            Folder("accounts-reports", "Financial reports", "lucideChartLine",
                "accounts.trial-balance", "accounts.profit-and-loss", "accounts.balance-sheet"),
            // In the order a new company is set up.
            Folder("accounts-setup", "Setup", "lucideSlidersHorizontal",
                "accounts.financial-years", "accounts.types-currencies", "accounts.levels", "accounts.designer",
                "accounts.control", "accounts.mappings"),
            Page("accounts.tax"),
        ]),
        new("administration", "Administration",
            [
                Page("admin.settings"), Page("admin.users"), Page("admin.roles"),
                // How the company itself is set up: its branches, document numbers and prints.
                Folder("admin-setup", "Company setup", "lucideServerCog", "admin.branches", "admin.numbering", "admin.print"),
                Page("admin.audit"), Page("admin.sidebar"),
            ]),
    ], []);
}

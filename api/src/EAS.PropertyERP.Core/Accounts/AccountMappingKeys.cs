namespace EAS.PropertyERP.Core.Accounts;

/// <param name="IsHead">True: points at a group under which accounts are created. False: points at an account that is posted to.</param>
public sealed record AccountMappingKey(string Key, string Label, string Group, bool IsHead, string DefaultNode);

/// <summary>
/// Every account a posting needs, by name. Seeded with the chart; an administrator can point a key at another account.
/// DefaultNode = SystemKey of the template node.
/// </summary>
public static class AccountMappingKeys
{
    // Heads: new accounts are created under these groups
    public const string CashHead = "CASH_HEAD";
    public const string BanksHead = "BANKS_HEAD";
    public const string CustomersHead = "CUSTOMERS_HEAD";
    public const string VendorsHead = "VENDORS_HEAD";
    public const string ScrapBuyersHead = "SCRAP_BUYERS_HEAD";
    public const string ContractorsHead = "CONTRACTORS_HEAD";
    public const string OtherPartiesHead = "OTHER_PARTIES_HEAD";
    public const string EmployeeAdvancesHead = "EMPLOYEE_ADVANCES_HEAD";
    public const string SalariesPayableHead = "SALARIES_PAYABLE_HEAD";

    // Accounts
    public const string CashDefault = "CASH_DEFAULT";
    public const string ChequesInHand = "CHEQUES_IN_HAND";
    public const string IssuedCheques = "ISSUED_CHEQUES";
    public const string InventoryRaw = "INV_RAW";
    public const string InventoryWip = "INV_WIP";
    public const string InventoryFinished = "INV_FG";
    public const string InventoryScrap = "INV_SCRAP";
    public const string InventoryPacking = "INV_PACKING";
    public const string SalesIncome = "SALES_INCOME";
    public const string SalesReturns = "SALES_RETURNS";
    public const string ScrapSales = "SCRAP_SALES";
    public const string DiscountReceived = "DISCOUNT_RECEIVED";
    public const string Cogs = "COGS";
    public const string ScrapCost = "SCRAP_COST";
    public const string StockAdjustment = "STOCK_ADJUSTMENT";
    public const string PurchaseFreight = "PURCHASE_FREIGHT";
    public const string GoodsReceivedNotBilled = "GRNI";
    public const string PurchasePriceDifference = "PURCHASE_PRICE_DIFF";
    public const string DiscountAllowed = "DISCOUNT_ALLOWED";
    public const string FreightOut = "FREIGHT_OUT";
    public const string WagesExpense = "WAGES_EXPENSE";
    public const string OvertimeExpense = "OVERTIME_EXPENSE";
    public const string SalaryExpense = "SALARY_EXPENSE";
    public const string ProductionLabourApplied = "PRODUCTION_LABOUR_APPLIED";
    public const string OverheadApplied = "OVERHEAD_APPLIED";
    public const string BankCharges = "BANK_CHARGES";
    public const string InputTax = "INPUT_TAX";
    public const string OutputTax = "OUTPUT_TAX";
    public const string OpeningBalanceEquity = "OPENING_BALANCE_EQUITY";
    public const string Rounding = "ROUNDING";

    public static IReadOnlyList<AccountMappingKey> All { get; } =
    [
        new(CashHead, "New cash accounts go under", "Cash and bank", true, "CASH"),
        new(BanksHead, "New bank accounts go under", "Cash and bank", true, "BANKS"),
        new(CashDefault, "Default cash account", "Cash and bank", false, "CASH_MAIN"),
        new(ChequesInHand, "Cheques received, not cleared", "Cash and bank", false, "CHEQUES_IN_HAND_AC"),
        new(IssuedCheques, "Cheques issued, not cleared", "Cash and bank", false, "ISSUED_CHEQUES_AC"),
        new(BankCharges, "Bank charges", "Cash and bank", false, "BANK_CHARGES_AC"),
        new(CustomersHead, "New customers go under", "Parties", true, "CUSTOMERS"),
        new(VendorsHead, "New vendors go under", "Parties", true, "VENDORS"),
        new(ScrapBuyersHead, "New scrap buyers go under", "Parties", true, "SCRAP_BUYERS"),
        new(ContractorsHead, "New contractors go under", "Parties", true, "CONTRACTORS"),
        new(OtherPartiesHead, "Other parties go under", "Parties", true, "OTHER_PARTIES"),
        new(EmployeeAdvancesHead, "Employee advances go under", "Parties", true, "EMPLOYEE_ADVANCES"),
        new(SalariesPayableHead, "Employee salaries payable go under", "Parties", true, "SALARIES_PAYABLE"),
        new(InventoryRaw, "Raw material stock", "Stock", false, "INV_RAW_AC"),
        new(InventoryWip, "Work in progress", "Stock", false, "INV_WIP_AC"),
        new(InventoryFinished, "Finished goods stock", "Stock", false, "INV_FG_AC"),
        new(InventoryScrap, "Scrap stock", "Stock", false, "INV_SCRAP_AC"),
        new(InventoryPacking, "Packing material stock", "Stock", false, "INV_PACKING_AC"),
        new(StockAdjustment, "Stock gain / loss", "Stock", false, "STOCK_ADJUSTMENT_AC"),
        new(SalesIncome, "Sales", "Sales", false, "SALES_AC"),
        new(SalesReturns, "Sales returns", "Sales", false, "SALES_RETURNS_AC"),
        new(ScrapSales, "Scrap sales", "Sales", false, "SCRAP_SALES_AC"),
        new(DiscountAllowed, "Discount allowed to customers", "Sales", false, "DISCOUNT_ALLOWED_AC"),
        new(FreightOut, "Freight on sales", "Sales", false, "FREIGHT_OUT_AC"),
        new(Cogs, "Cost of goods sold", "Sales", false, "COGS_AC"),
        new(ScrapCost, "Cost of scrap sold", "Sales", false, "SCRAP_COST_AC"),
        new(DiscountReceived, "Discount received from vendors", "Purchasing", false, "DISCOUNT_RECEIVED_AC"),
        new(PurchaseFreight, "Freight and cartage on purchases", "Purchasing", false, "PURCHASE_FREIGHT_AC"),
        new(GoodsReceivedNotBilled, "Goods received, not billed", "Purchasing", false, "GRNI_AC"),
        new(PurchasePriceDifference, "Purchase price differences (bill vs GRN)", "Purchasing", false, "PURCHASE_PRICE_DIFF_AC"),
        new(InputTax, "Sales tax paid (input)", "Tax", false, "INPUT_TAX_AC"),
        new(OutputTax, "Sales tax collected (output)", "Tax", false, "OUTPUT_TAX_AC"),
        new(WagesExpense, "Direct wages", "Payroll and production", false, "WAGES_AC"),
        new(OvertimeExpense, "Overtime", "Payroll and production", false, "OVERTIME_AC"),
        new(SalaryExpense, "Office salaries", "Payroll and production", false, "SALARIES_AC"),
        new(ProductionLabourApplied, "Labour charged to production", "Payroll and production", false, "LABOUR_APPLIED_AC"),
        new(OverheadApplied, "Overheads charged to production", "Payroll and production", false, "OVERHEAD_APPLIED_AC"),
        new(OpeningBalanceEquity, "Opening balances", "General", false, "OPENING_EQUITY_AC"),
        new(Rounding, "Rounding differences", "General", false, "ROUNDING_AC"),
    ];

    private static readonly Dictionary<string, AccountMappingKey> ByKey = All.ToDictionary(k => k.Key);

    public static AccountMappingKey? Find(string key) => ByKey.GetValueOrDefault(key);

    public static string HeadFor(PartyType type) => type switch
    {
        PartyType.Customer => CustomersHead,
        PartyType.Vendor => VendorsHead,
        PartyType.ScrapBuyer => ScrapBuyersHead,
        PartyType.Contractor => ContractorsHead,
        PartyType.Employee => SalariesPayableHead,
        _ => OtherPartiesHead,
    };
}

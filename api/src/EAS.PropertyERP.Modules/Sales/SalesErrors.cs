namespace EAS.PropertyERP.Modules.Sales;

public static class SalesErrors
{
    public const string Invalid = "sale_invalid";
    public const string NotFound = "sale_not_found";
    /// <summary>The sale takes the customer past the credit limit and the company stops that.</summary>
    public const string OverCreditLimit = "sale_over_credit_limit";
    /// <summary>A line sells below its batch cost and the company stops that.</summary>
    public const string BelowCost = "sale_below_cost";
    /// <summary>Goods of the invoice came back on another document: cancel that first.</summary>
    public const string InUse = "sale_in_use";
}

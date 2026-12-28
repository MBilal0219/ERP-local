namespace EAS.PropertyERP.Modules.Purchasing;

public static class PurchasingErrors
{
    public const string Invalid = "purchase_invalid";
    public const string NotFound = "purchase_not_found";
    public const string OrderNotFound = "purchase_order_not_found";
    /// <summary>Its stock has been used: cancel is refused.</summary>
    public const string InUse = "purchase_in_use";
}

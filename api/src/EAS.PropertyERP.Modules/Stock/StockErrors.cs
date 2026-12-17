namespace EAS.PropertyERP.Modules.Stock;

public static class StockErrors
{
    public const string StoreNotFound = "store_not_found";
    public const string StoreInvalid = "store_invalid";
    public const string StoreNameTaken = "store_name_taken";
    public const string StoreInUse = "store_in_use";
    public const string StoreInactive = "store_inactive";

    public const string Insufficient = "stock_insufficient";
    public const string BatchNotFound = "stock_batch_not_found";
    public const string BatchNoTaken = "stock_batch_no_taken";
    public const string DocumentInvalid = "stock_document_invalid";
    public const string DocumentNotFound = "stock_document_not_found";
}

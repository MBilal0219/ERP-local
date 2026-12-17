using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Products;

namespace EAS.PropertyERP.Modules.Stock;

/// <summary>Which stock account holds a product's value (perpetual inventory, ERP module 07).</summary>
public static class StockAccounts
{
    public static string KeyFor(ProductType type) => type switch
    {
        ProductType.Raw => AccountMappingKeys.InventoryRaw,
        ProductType.Consumable => AccountMappingKeys.InventoryPacking,
        ProductType.SemiFinished => AccountMappingKeys.InventoryWip,
        ProductType.Scrap => AccountMappingKeys.InventoryScrap,
        _ => AccountMappingKeys.InventoryFinished,
    };
}

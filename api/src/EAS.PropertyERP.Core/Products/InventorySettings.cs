using EAS.PropertyERP.Core.Tenancy;

namespace EAS.PropertyERP.Core.Products;

/// <summary>
/// The company's inventory switches (eas-accounts' Inventory Company Control): which parts of the item master and stock
/// documents it uses. One row per company; no row = the defaults. Off only hides a part: data already saved stays.
/// </summary>
public class InventorySettings : ITenantOwned
{
    public Guid TenantId { get; set; }
    /// <summary>Colours and sizes on the item master.</summary>
    public bool VariantsEnabled { get; set; } = true;
    public bool ItemImageEnabled { get; set; } = true;
    /// <summary>Manufacturer or supplier barcodes beside the item's own.</summary>
    public bool AlternateBarcodeEnabled { get; set; } = true;
    /// <summary>An expiry date on new batches.</summary>
    public bool BatchExpiryEnabled { get; set; } = true;
    /// <summary>A new batch of a batch-tracked item must have its expiry (only while <see cref="BatchExpiryEnabled"/>).</summary>
    public bool ExpiryRequired { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public Guid? UpdatedByUserId { get; set; }
}

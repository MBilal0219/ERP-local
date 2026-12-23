using EAS.PropertyERP.Core.Tenancy;

namespace EAS.PropertyERP.Core.Company;

/// <summary>
/// The Form Designer: how one field of one form shows for the company (eas-accounts' Inventory Form Designer, applied).
/// No row = the field as built. The forms and their fields are listed by the screens; the server checks only the
/// required fields it knows (<c>ProductService</c> for the item master).
/// </summary>
public class FormFieldSetting : ITenantOwned
{
    public const int MaxKey = 60;
    public Guid TenantId { get; set; }
    /// <summary>The form, e.g. "product".</summary>
    public string FormKey { get; set; } = default!;
    /// <summary>The field, e.g. "brand".</summary>
    public string FieldKey { get; set; } = default!;
    /// <summary>Its own label; null = the built one.</summary>
    public string? Caption { get; set; }
    public bool IsVisible { get; set; } = true;
    public bool IsRequired { get; set; }
    /// <summary>Filled when the record is made, locked after.</summary>
    public bool IsReadOnly { get; set; }
    /// <summary>Its place among the fields of its card; null = as built.</summary>
    public int? SortOrder { get; set; }
}

using EAS.PropertyERP.Core.Products;

namespace EAS.PropertyERP.Modules.Products.Units;

/// <summary>
/// One unit as the setup page shows it. Definition: "1 KG = 1000 Gram"; BaseFactor: how many of the group's smallest unit
/// (BaseCode) one of it holds. Used: other units are defined by it (it cannot be deleted and its group cannot change).
/// </summary>
public sealed record UnitItem(
    Guid Id, UnitGroup Group, string Name, string Code, decimal DefQty, Guid? DefUnitId, string? DefCode, decimal BaseFactor, string BaseCode,
    string Definition, bool IsGroupBase, bool AllowItemOverride, bool AllowLineOverride, bool IsSystem, int SortOrder, bool IsActive, bool Used);

public sealed record SaveUnitCommand(
    UnitGroup Group, string Name, string Code, decimal DefQty, Guid? DefUnitId, bool AllowItemOverride, bool AllowLineOverride, int? SortOrder, bool IsActive);

public static class ProductErrors
{
    public const string UnitNotFound = "unit_not_found";
    public const string UnitInvalid = "unit_invalid";
    public const string UnitNameTaken = "unit_name_taken";
    public const string UnitInUse = "unit_in_use";
    public const string UnitBaseLocked = "unit_base_locked";
}

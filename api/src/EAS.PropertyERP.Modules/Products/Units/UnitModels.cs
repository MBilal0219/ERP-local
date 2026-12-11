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

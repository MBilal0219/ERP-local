namespace EAS.PropertyERP.Modules.Products.Catalog;

/// <summary>Path: "Finished goods › Mora mechanisms". Used: has sub-categories, families or products (cannot be deleted).</summary>
public sealed record CategoryItem(Guid Id, Guid? ParentId, string Name, string Path, int Depth, int SortOrder, bool IsActive, int ProductCount, bool Used);

public sealed record SaveCategoryCommand(Guid? ParentId, string Name, int? SortOrder, bool IsActive);

public sealed record FamilyItem(Guid Id, Guid? CategoryId, string? CategoryPath, string Name, string? Description, bool IsActive, int ProductCount);

public sealed record SaveFamilyCommand(Guid? CategoryId, string Name, string? Description, bool IsActive);

namespace EAS.PropertyERP.Modules.Products.Import;

/// <summary>Ready: will be created. Exists: a product with this SKU is already there, so the row is left alone. Error: fix it first.</summary>
public enum ImportRowStatus
{
    Ready = 1,
    Exists = 2,
    Error = 3,
}

/// <param name="Row">The row number on the Products sheet.</param>
/// <param name="Units">The product's units as the file lists them: "Pcs, Dozen, Box (12 Dozen)".</param>
/// <param name="Errors">Every problem of the row, including its rows on the Units sheet.</param>
public sealed record ImportRowItem(
    int Row, string Sku, string Name, string? Type, string? Category, string? Family, string? BaseUnit, string Units, decimal? RetailPrice,
    ImportRowStatus Status, IReadOnlyList<string> Errors);

/// <param name="NewCategories">Category paths the import will create ("Finished goods › Valves").</param>
/// <param name="NewFamilies">Families the import will create.</param>
/// <param name="FileErrors">Problems with the file itself (a missing column, a Units row of an unknown SKU).</param>
public sealed record ImportPreview(
    int Total, int Ready, int Existing, int Invalid, IReadOnlyList<string> NewCategories, IReadOnlyList<string> NewFamilies,
    IReadOnlyList<string> FileErrors, IReadOnlyList<ImportRowItem> Rows);

public sealed record ImportResult(int Created, int Skipped, int CategoriesCreated, int FamiliesCreated);

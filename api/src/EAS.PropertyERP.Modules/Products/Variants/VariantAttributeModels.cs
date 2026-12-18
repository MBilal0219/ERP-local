namespace EAS.PropertyERP.Modules.Products.Variants;

/// <summary>A value of an attribute. Used: some variant has it (it can be switched off, not removed).</summary>
public sealed record VariantValueItem(Guid Id, string Value, string Code, int SortOrder, bool IsActive, bool Used);

/// <summary>Colour, Size, Finish… with its values. ProductCount: products whose variants use it.</summary>
public sealed record VariantAttributeItem(Guid Id, string Name, int SortOrder, bool IsActive, int ProductCount, IReadOnlyList<VariantValueItem> Values);

/// <param name="Id">Null = a new value; an existing value keeps its id so variants that use it keep it.</param>
/// <param name="Code">Empty = made from the value ("Red" → "RED", "1/2\"" → "12").</param>
public sealed record SaveVariantValue(Guid? Id, string Value, string? Code, bool IsActive = true);

public sealed record SaveVariantAttributeCommand(string Name, int? SortOrder, bool IsActive, IReadOnlyList<SaveVariantValue> Values);

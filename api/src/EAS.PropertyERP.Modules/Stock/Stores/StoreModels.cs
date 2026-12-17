using EAS.PropertyERP.Core.Stock;

namespace EAS.PropertyERP.Modules.Stock.Stores;

/// <param name="InUse">Has stock movements: it can be closed, not deleted.</param>
public sealed record StoreItem(Guid Id, Guid BranchId, string BranchName, string Name, StoreKind Kind, int SortOrder, bool IsActive, bool InUse);

/// <param name="BranchId">Null = the selected / default branch. Cannot change once the store has movements.</param>
public sealed record SaveStoreCommand(Guid? BranchId, string Name, StoreKind Kind, int? SortOrder, bool IsActive);

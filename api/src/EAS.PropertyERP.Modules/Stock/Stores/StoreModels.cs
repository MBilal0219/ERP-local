using EAS.PropertyERP.Core.Stock;

namespace EAS.PropertyERP.Modules.Stock.Stores;

/// <param name="InUse">Has stock movements: it can be closed, not deleted.</param>
/// <param name="UserIds">Who may work it; empty = everyone in the branch.</param>
public sealed record StoreItem(Guid Id, Guid BranchId, string BranchName, string Name, StoreKind Kind, int SortOrder, bool IsActive, bool InUse,
    IReadOnlyList<Guid> UserIds);

/// <summary>A member who can be given a store.</summary>
public sealed record StoreUserOption(Guid Id, string Name);

/// <param name="BranchId">Null = the selected / default branch. Cannot change once the store has movements.</param>
/// <param name="UserIds">Null = keep who may work it; empty = everyone in the branch.</param>
public sealed record SaveStoreCommand(Guid? BranchId, string Name, StoreKind Kind, int? SortOrder, bool IsActive, IReadOnlyList<Guid>? UserIds = null);

using EAS.PropertyERP.Core.Tenancy;

namespace EAS.PropertyERP.Core.Company;

/// <summary>A place of business of the tenant (shop, factory, warehouse). Exactly one is the head office.</summary>
public class Branch : ITenantOwned
{
    public const string HeadOfficeCode = "HO";
    public const string HeadOfficeName = "Head office";

    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Code { get; set; } = default!;
    public string Name { get; set; } = default!;
    public string? Address { get; set; }
    public string? City { get; set; }
    public string? Phone { get; set; }
    public bool IsHeadOffice { get; set; }
    public bool IsActive { get; set; } = true;
    /// <summary>Module 04: the cash account this branch's cash vouchers start with. Null = none chosen yet.</summary>
    public Guid? DefaultCashAccountId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
}

/// <summary>Branches a member may work in. Members with Branches.ViewAll (and the owner) reach every branch.</summary>
public class UserBranch : ITenantOwned
{
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    public Guid BranchId { get; set; }
    /// <summary>Selected when the user signs in. At most one per user and tenant.</summary>
    public bool IsDefault { get; set; }
}

/// <summary>What the caller may see. SelectedId narrows to one branch (top-bar switcher).</summary>
public sealed record BranchAccess(bool All, IReadOnlyList<Guid> AllowedIds, Guid? SelectedId, Guid? DefaultId)
{
    /// <summary>Branch ids that list queries must filter on.</summary>
    public IReadOnlyList<Guid> VisibleIds => SelectedId is { } id ? [id] : AllowedIds;

    public bool Allows(Guid branchId) => AllowedIds.Contains(branchId);
}

/// <summary>
/// The branch check of every business endpoint (ERP module 02 §3–4). The optional X-Branch-Id header can only narrow
/// what the caller is allowed to see; a branch outside their access is answered like one that does not exist.
/// </summary>
public interface IBranchScope
{
    Task<BranchAccess> GetAsync(CancellationToken ct = default);

    /// <summary>The ACTIVE branch a new record belongs to: the requested one, else the selected or default one. 404 when not allowed.</summary>
    Task<Guid> ResolveForWriteAsync(Guid? requested, CancellationToken ct = default);

    /// <summary>404 unless the caller may see records of this branch.</summary>
    Task EnsureAllowedAsync(Guid branchId, CancellationToken ct = default);
}

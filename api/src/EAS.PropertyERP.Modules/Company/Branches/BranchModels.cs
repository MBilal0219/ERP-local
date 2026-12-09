namespace EAS.PropertyERP.Modules.Company.Branches;

public sealed record BranchItem(
    Guid Id, string Code, string Name, string? Address, string? City, string? Phone, bool IsHeadOffice, bool IsActive, int Users);

public sealed record SaveBranchCommand(string Code, string Name, string? Address, string? City, string? Phone, bool IsActive);

/// <summary>Branches one user may work in. AllBranches: the owner or a holder of Branches.ViewAll (no rows needed).</summary>
public sealed record UserBranches(bool AllBranches, IReadOnlyList<Guid> BranchIds, Guid? DefaultBranchId);

public static class CompanyErrors
{
    public const string BranchNotFound = "branch_not_found";
    public const string BranchCodeTaken = "branch_code_taken";
    public const string BranchNameTaken = "branch_name_taken";
    public const string BranchInUse = "branch_in_use";
    public const string BranchInactive = "branch_inactive";
    public const string BranchRequired = "branch_required";
    public const string HeadOfficeLocked = "head_office_locked";
    public const string BranchInvalid = "branch_invalid";
    public const string ModuleUnknown = "module_unknown";
    public const string ModuleNotAvailable = "module_not_available";
    public const string ModuleRequired = "module_required_by_others";
    public const string ModuleDisabled = "module_disabled";
    public const string SeriesNotFound = "series_not_found";
    public const string SeriesInvalid = "series_invalid";
    public const string SeriesActiveExists = "series_active_exists";
    public const string SeriesPrefixTaken = "series_prefix_taken";
    public const string SeriesInUse = "series_in_use";
    public const string SeriesMissing = "series_missing";
}

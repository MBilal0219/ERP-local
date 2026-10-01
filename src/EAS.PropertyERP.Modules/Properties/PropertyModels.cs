using EAS.PropertyERP.Core.Properties;

namespace EAS.PropertyERP.Modules.Properties;

public sealed record SavePlazaCommand(string Name, string? Code, string? Address, string? City, int? Floors, string? Notes);

public sealed record SaveUnitCommand(
    string UnitNo, string? Floor, UnitType Type, UnitStatus Status, decimal? AreaSqFt, decimal? MonthlyRent, decimal? SalePrice,
    string? OccupantName, string? Notes);

public sealed record PlazaItem(
    Guid Id, string Name, string? Code, string? Address, string? City, int? Floors, string? Notes, DateTimeOffset CreatedAt,
    int Units, int Available, int Rented, int Sold, int Reserved, decimal MonthlyRent);

public sealed record UnitItem(
    Guid Id, Guid PlazaId, string PlazaName, string UnitNo, string? Floor, UnitType Type, UnitStatus Status, decimal? AreaSqFt,
    decimal? MonthlyRent, decimal? SalePrice, string? OccupantName, string? Notes);

/// <summary>Dashboard numbers of the current tenant.</summary>
public sealed record PropertySummary(int Plazas, int Units, int Available, int Rented, int Sold, int Reserved, decimal MonthlyRent);

public static class PropertyErrors
{
    public const string PlazaNotFound = "plaza_not_found";
    public const string PlazaNameTaken = "plaza_name_taken";
    public const string PlazaInUse = "plaza_in_use";
    public const string UnitNotFound = "unit_not_found";
    public const string UnitNoTaken = "unit_no_taken";
    public const string MaxPlazasReached = "max_plazas_reached";
    public const string MaxUnitsReached = "max_units_reached";
}

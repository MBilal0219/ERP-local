using EAS.PropertyERP.Core.Tenancy;

namespace EAS.PropertyERP.Core.Properties;

public enum UnitType { Shop = 1, Office = 2, Apartment = 3, Other = 9 }

public enum UnitStatus { Available = 1, Rented = 2, Sold = 3, Reserved = 4 }

/// <summary>M04 — a building / commercial plaza of the tenant. Soft delete (blocked while it has units).</summary>
public class Plaza : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Name { get; set; } = default!;
    public string? Code { get; set; }
    public string? Address { get; set; }
    public string? City { get; set; }
    public int? Floors { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
}

/// <summary>M04 — a shop / office / apartment inside a plaza. UnitNo is unique within the plaza. Soft delete.</summary>
public class Unit : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid PlazaId { get; set; }
    public string UnitNo { get; set; } = default!;
    public string? Floor { get; set; }
    public UnitType Type { get; set; }
    public UnitStatus Status { get; set; }
    public decimal? AreaSqFt { get; set; }
    public decimal? MonthlyRent { get; set; }
    public decimal? SalePrice { get; set; }
    /// <summary>Who rents / owns it for now (free text until the Parties module exists).</summary>
    public string? OccupantName { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
}

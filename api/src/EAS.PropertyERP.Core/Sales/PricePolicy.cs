using EAS.PropertyERP.Core.Tenancy;

namespace EAS.PropertyERP.Core.Sales;

/// <summary>
/// A customer's price policy (eas-accounts' Customer Price Policy): item rates in dated versions. The version in force on
/// an invoice date is the one with the latest effective date on or before it; an item it does not list keeps the price list.
/// </summary>
public class PricePolicyVersion : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid PartyId { get; set; }
    /// <summary>1, 2, 3… per customer.</summary>
    public int VersionNo { get; set; }
    public DateOnly EffectiveDate { get; set; }
    public string? Remarks { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
    public List<PricePolicyRate> Rates { get; set; } = [];
}

/// <summary>One item's rate in a version, per its base unit (an invoice line multiplies it by its unit's factor).</summary>
public class PricePolicyRate : ITenantOwned
{
    public Guid TenantId { get; set; }
    public Guid VersionId { get; set; }
    public Guid ProductId { get; set; }
    public decimal Rate { get; set; }
}

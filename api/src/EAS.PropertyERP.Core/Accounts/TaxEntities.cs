using EAS.PropertyERP.Core.Tenancy;

namespace EAS.PropertyERP.Core.Accounts;

/// <summary>Sales tax on or off for the company (one row per company; no row = off).</summary>
public class TaxSettings : ITenantOwned
{
    public Guid TenantId { get; set; }
    public bool Enabled { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public Guid? UpdatedByUserId { get; set; }
}

/// <summary>
/// The company's sales tax rate from a date on. A new rate is a new row, so the old ones stay on record; a document
/// takes the rate of its own date and keeps it on each line (TaxPercent), so later changes never touch it.
/// </summary>
public class TaxRate : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public decimal Percent { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
}

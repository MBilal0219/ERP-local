# M11 — Leasing & Rent Mandates (outline)

**Status:** 🟦 Outline (scope + data model + rules only)  **Phase:** 2  **Depends on:** M04, M04b, M05, M07, M09  **Decisions:** D4, D5, D6, D8, D9, D10

> Outline written on 2026-10-01 so that M04, M04b and M05 stay compatible. API, screens, tests and checklist are added
> when this module is scheduled.

## 1. Purpose

Renting a unit is a **Lease**: a renter, a period, a rent with its pricing snapshot, a deposit and escalation terms. Rent
is never a field on the unit. The lease's **management mode** decides whether the company bills and collects the rent.

## 2. Scope

**In:** leases · management mode · rent pricing snapshot · escalation and amendment · security deposit · monthly rent
obligations · occupancy records · termination · the below-standard report (with M04b).

**Out:** rent slips and consolidated bills (M14) · receipts (M09) · rent guarantee (M12) · maintenance charges (M13).

## 3. Data model (tenant-owned)

```csharp
public enum ManagementMode { CompanyOwned = 1, CompanyManaged = 2, OwnerManaged = 3 }   // system behaviour → enum (D9)
public enum LeaseStatus    { Draft = 1, Active = 2, Ended = 3, Terminated = 4 }
public enum EscalationType { None = 0, Percent = 1, FixedAmount = 2 }

public class Lease : ITenantOwned
{
    public Guid Id { get; set; }  public Guid TenantId { get; set; }
    public string LeaseNo { get; set; } = default!;
    public Guid UnitId { get; set; }  public Guid RenterPartyId { get; set; }
    public ManagementMode ManagementMode { get; set; }
    public LeaseStatus Status { get; set; }
    public DateOnly StartDate { get; set; }  public DateOnly? EndDate { get; set; }
    public int RentDueDay { get; set; }                   // day of month
    public decimal SecurityDeposit { get; set; }
    public EscalationType EscalationType { get; set; }  public decimal EscalationValue { get; set; }  public int EscalationEveryMonths { get; set; }
    public decimal? ManagementFeePct { get; set; }        // CompanyManaged only
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }  public Guid CreatedByUserId { get; set; }
}
public class LeaseRentPeriod : ITenantOwned    // one row per rent level: the first rent, each escalation, each amendment
{
    public Guid Id; public Guid TenantId; public Guid LeaseId; public DateOnly FromDate; public DateOnly? ToDate;
    public PricingSnapshot Pricing;            // Purpose = Rent; AgreedAmount = monthly rent for this period (D4)
    public string Cause;                       // "Initial" | "Escalation" | "Amendment"
}
public class OccupancyRecord : ITenantOwned    // D8
{ public Guid Id; public Guid TenantId; public Guid UnitId; public Guid PartyId; public DateOnly FromDate; public DateOnly? ToDate; public Guid? LeaseId; }
```

## 4. Rules

1. **Management mode (D9)** is derived from ownership (M07) and confirmed by the user:

| Mode | Owner | Standard pricing + D5 | Company receivable from renter | Company payable to owner |
|---|---|---|---|---|
| CompanyOwned | the tenant itself (`IsSelf`) | yes | yes — full rent | — |
| CompanyManaged | a third party, company collects (rent mandate) | yes | yes — full rent | yes — rent less management fee |
| OwnerManaged | a third party, owner collects | no — rent is only recorded | **none** | none |

2. **Rent = snapshot (D4).** The first rent period stores the rate card version, rate, area, premiums, standard monthly rent,
   agreed rent and variance. Below standard needs a reason and `Pricing.ApproveDiscount` (D5), except in OwnerManaged mode.
3. **Rate changes never touch a lease (D6).** Rent changes only by **escalation** (automatic, on its date) or **amendment**
   (manual, agreed). Each writes a new `LeaseRentPeriod` with a fresh snapshot priced against the rate card of that date, so
   the gap to the current standard is always known — this is the source of the "agreements below current standard rate" report.
4. **Obligations (D10).** A Hangfire tenant job raises one rent obligation per lease per month from the rent period in
   force (idempotent, M09 §4.5), for CompanyOwned and CompanyManaged only. The security deposit is its own obligation and
   is a liability to refund, never income. Broken months are pro-rated by days.
5. **Occupancy (D8).** Activating a lease opens an `OccupancyRecord` for the renter; ending it closes the record. Owner
   self-use is an occupancy record without a lease.
6. **One active lease per unit and period.** Overlapping active leases on the same unit are rejected.
7. **Active leases are not edited**; changes are amendments, endings are terminations with a settlement of open obligations
   and the deposit.
8. The renter role flag is set on the party (M05).

## 5. Open points
- Escalation priced against the then-current rate card, or simply the old rent + %? (This outline: old rent + %, with the
  new snapshot recording the then-current standard for comparison.)
- Rent in advance vs in arrears; grace days; late fee.
- CompanyManaged: pay the owner when rent is received, or on a fixed date regardless?

## 6. Changelog
- 2026-10-01 — Outline written (Stage 1).

# M07 — Ownership Ledger (outline)

**Status:** 🟦 Outline (scope + data model + rules only)  **Phase:** 2  **Depends on:** M04, M05  **Decisions:** D7, D8

> Outline written on 2026-10-01 so that M04, M04b and M05 stay compatible. API, screens, tests and checklist are added
> when this module is scheduled.

## 1. Purpose

Who owns each unit, in what share, from when to when. Ownership is a **chain of records per unit**, never a field on the
unit, so the full history (and every sale) can be traced.

## 2. Scope

**In:** ownership records per unit with shares and dates · opening ownership (who owned what when the tenant started using
the system) · the rule that shares total 100% · "owner as of date" queries · company-owned vs third-party-owned.

**Out:** the sale that causes a transfer (M08) · possession (M08) · occupancy (M11) · money (M09).

## 3. Data model (tenant-owned)

```csharp
public enum OwnershipSource { Opening = 1, Deal = 2, Transfer = 3 }   // Transfer = gift / inheritance / correction, no money

public class OwnershipRecord : ITenantOwned
{
    public Guid Id { get; set; }  public Guid TenantId { get; set; }
    public Guid UnitId { get; set; }  public Guid PartyId { get; set; }
    public decimal SharePct { get; set; }                 // decimal(7,4), > 0 and ≤ 100
    public DateOnly FromDate { get; set; }  public DateOnly? ToDate { get; set; }    // null = current
    public OwnershipSource Source { get; set; }  public Guid? SourceDealId { get; set; }
    public Guid? PreviousRecordId { get; set; }           // chain link (which holding this one came from)
    public DateTimeOffset CreatedAt { get; set; }  public Guid CreatedByUserId { get; set; }
}
```

## 4. Rules

1. **Unit level.** Ownership attaches to the unit (never to a plaza or floor).
2. **Shares total 100%.** On any date on which a unit has owners, the sum of `SharePct` of the records covering that date
   is exactly 100. A unit may have no ownership records yet (not set up).
3. **Records are never edited or deleted.** A change closes records (`ToDate`) and opens new ones in one transaction; a
   mistake is corrected by a reversing transfer.
4. **Partial shares.** A sale can move part of one owner's share to one or more buyers; the seller keeps a record for the rest.
5. **Company-owned** = the owner is a party with `IsSelf` (M05). This drives D9: standard rent pricing and company
   receivables apply to company-owned (and company-managed) units.
6. **Ownership ≠ Possession ≠ Occupancy (D8).** Three separate record sets with their own dates:

| Record | Meaning | Lives in |
|---|---|---|
| `OwnershipRecord` | legal owner(s) and shares | M07 |
| `PossessionRecord` (UnitId, PartyId, FromDate, ToDate, SourceDealId) | who has been handed the unit (may be before full payment, or lag the sale) | M08 |
| `OccupancyRecord` (UnitId, PartyId, FromDate, ToDate, LeaseId?) | who actually uses it: a renter or the owner | M11 |

7. A unit referenced by any of these records has its code and location fields frozen (M04 §5) and cannot be deleted.

## 5. Open points
- Resale before full payment: does the unpaid balance move to the new buyer, or is the transfer blocked? (open business question)
- Does legal ownership move on deal confirmation, on full payment, or on a separate "transfer" step? (M08)

## 6. Changelog
- 2026-10-01 — Outline written (Stage 1).

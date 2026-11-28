# M04b — Rate Cards & Standard Pricing

**Status:** 🟦 Spec ready  **Phase:** 2 — Business modules  **Depends on:** M04  **Decisions:** D2, D3, D4, D5, D6

---

## 1. Purpose

The tenant keeps a **rate per square foot** for every plaza + floor level + category, separately for rent and for sale.
From a unit's area the system works out the **standard amount**. A lease or a sale may agree a different amount; both
numbers are stored forever, so profit, discounts and the effect of inflation can be reported.

## 2. Scope

**In:** rate cards with dated versions · corner and frontage premiums · the standard-amount calculator · the pricing
snapshot stored on every lease and deal · the discount rule (D5) · the "agreements below current standard rate" report (D6).

**Out:** leases, deals and their obligations (M08, M09, M11) — they *use* the calculator and the snapshot defined here.

## 3. Data model

### 3.1 RateCard (tenant-owned, RLS, composite FKs)

```csharp
public enum PricingPurpose { Rent = 1, Sale = 2 }      // system concept, not a business list → enum is fine

public class RateCard : ITenantOwned
{
    public Guid Id { get; set; }  public Guid TenantId { get; set; }
    public Guid PlazaId { get; set; }  public Guid FloorLevelId { get; set; }  public Guid CategoryId { get; set; }   // the KEY (D2)
    public PricingPurpose Purpose { get; set; }
    public int VersionNo { get; set; }                  // 1, 2, 3 … per key + purpose
    public decimal RatePerSqFt { get; set; }            // decimal(18,2); Rent = per sq ft per month, Sale = per sq ft
    public decimal CornerPremiumPct { get; set; }       // decimal(5,2), 0–100, default 0
    public decimal FrontagePremiumPct { get; set; }     // decimal(5,2), 0–100, default 0 (road-facing)
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }          // null = current / open-ended
    public string? Reason { get; set; }                 // e.g. "Annual revision 2027"
    public DateTimeOffset CreatedAt { get; set; }  public Guid CreatedByUserId { get; set; }
}
// Unique (TenantId, PlazaId, FloorLevelId, CategoryId, Purpose, VersionNo) and (…, Purpose, EffectiveFrom).
// (PlazaId, FloorLevelId) → PlazaFloors: a rate can only exist for a floor the plaza has.
```

### 3.2 PricingSnapshot (value object, D4)

Owned type embedded in `Lease` (M11) and `Deal` (M08) — the same columns in both, so reports can union them.

```csharp
public sealed record PricingSnapshot
{
    public PricingPurpose Purpose { get; init; }
    public DateOnly PricedAsOf { get; init; }
    public Guid? RateCardId { get; init; }  public int? RateCardVersionNo { get; init; }   // null when no rate card applied
    public decimal? RatePerSqFt { get; init; }
    public decimal AreaSqFt { get; init; }
    public decimal CornerPremiumPct { get; init; }  public decimal FrontagePremiumPct { get; init; }   // the % actually applied (0 when the unit is not corner / road-facing)
    public decimal? StandardAmount { get; init; }
    public decimal AgreedAmount { get; init; }
    public decimal? VarianceAmount { get; init; }      // Agreed − Standard (negative = discount)
    public decimal? VariancePct { get; init; }         // decimal(7,2)
    public string? BelowStandardReason { get; init; }
    public Guid? DiscountApprovedByUserId { get; init; }  public DateTimeOffset? DiscountApprovedAt { get; init; }
}
```
A snapshot is written once when the agreement is confirmed and never recalculated.

## 4. Rules (non-negotiable)

### 4.1 Versions (D3)
1. A rate card row is **never edited and never deleted**. There is no update or delete endpoint.
2. "New version" for a key + purpose inserts version N+1 with its `EffectiveFrom` and sets `EffectiveTo = newFrom − 1 day`
   on version N. Closing the previous version is the only change ever made to an existing row, done once by the system.
3. `EffectiveFrom` of a new version must be later than the `EffectiveFrom` of the latest version (no back-dating, no
   overlap, at most one open version). Future dates are allowed (a scheduled revision).
4. Backstop in the database: trigger `TR_RateCards_Immutable` rejects `DELETE` and any `UPDATE` other than
   `EffectiveTo` going from NULL to a date.
5. Version selection for a date `d`: the row with `EffectiveFrom ≤ d` and (`EffectiveTo` is null or `≥ d`). None → "no rate card".

### 4.2 Standard amount (D2)
```
premiums       = (unit.IsCorner ? CornerPremiumPct : 0) + (unit.IsRoadFacing ? FrontagePremiumPct : 0)     // additive
StandardAmount = round( CoveredAreaSqFt × RatePerSqFt × (1 + premiums / 100), 2, MidpointRounding.AwayFromZero )
```
- Rent standard = amount **per month**. Sale standard = total price.
- The key is the unit's plaza + floor level + category. External properties (no plaza) and keys without a rate → no standard
  amount; the agreement stores only the agreed amount and is listed as "no standard rate" in reports.

### 4.3 Agreed amount (D5)
- Agreed ≥ Standard: allowed for anyone who may create the agreement; variance stored.
- Agreed < Standard: needs a `BelowStandardReason` **and** the acting user must hold `Pricing.ApproveDiscount`
  (else 403 `discount_requires_approval`). Approver and time are stored in the snapshot; audit `pricing.discount.approved`.
- Not applied where there is no standard amount, nor to owner-managed leases (D9 — rent is only recorded).

### 4.4 Rate changes and existing agreements (D6)
- A new version affects **new** agreements only (those priced on or after its `EffectiveFrom`).
- Existing leases and sales keep their snapshot. A lease's rent changes only through escalation or amendment (M11),
  which writes a new snapshot.
- Report **Agreements below current standard rate**: for every active lease (and every sale not yet completed), compare the
  current agreed amount with the standard amount from *today's* rate card. Columns: unit, party, agreed, snapshot standard,
  current standard, gap amount and %, since when. Purely a review list — it changes nothing.

## 5. Calculator service

```csharp
public interface IStandardPriceCalculator
{
    Task<PriceQuote> QuoteForUnitAsync(Guid unitId, PricingPurpose purpose, DateOnly asOf, CancellationToken ct);
    Task<PriceQuote> QuoteAsync(PriceQuoteRequest request, CancellationToken ct);   // unsaved unit: plaza, floor, category, area, flags
}
public sealed record PriceQuote(bool HasRate, Guid? RateCardId, int? VersionNo, decimal? RatePerSqFt, decimal AreaSqFt,
    decimal CornerPremiumPct, decimal FrontagePremiumPct, decimal? StandardAmount);

public static class PricingPolicy   // builds + validates the snapshot from a quote and an agreed amount (§4.3)
{ public static PricingSnapshot Build(PriceQuote quote, decimal agreed, string? reason, ApproverContext approver); }
```
Pure calculation lives in one static function so the same numbers come out of the unit form preview, leases, deals and reports.

## 6. API

| Method | Route | Permission |
|---|---|---|
| GET | `/api/rate-cards` (plazaId, purpose, `asOf` default today → current rate per floor × category) | RateCards.View |
| GET | `/api/rate-cards/history` (plazaId, floorLevelId, categoryId, purpose → all versions, newest first) | RateCards.View |
| POST | `/api/rate-cards` (first version for a key, or a **new version**) | RateCards.Manage |
| POST | `/api/rate-cards/bulk-revision` (plazaId, purpose, % increase, effectiveFrom → new version for every key; inflation revision) | RateCards.Manage |
| GET | `/api/pricing/quote` (unitId *or* plazaId + floorLevelId + categoryId + area + isCorner + isRoadFacing; purpose; asOf) | Units.View |
| GET | `/api/reports/below-standard` (purpose, plazaId) — built with M11 / M08, contract fixed here | RateCards.View |

No `PUT`, no `DELETE` on rate cards. Audit: `ratecard.created`, `ratecard.version.created`, `ratecard.bulk_revision`.

## 7. Angular

```
features/rate-cards/   pages/rate-cards (plaza + purpose switch; grid: floor × category → current rate, premiums, effective from)
                       pages/rate-card-history (version list for one key, read-only, current version highlighted)
                       pages/rate-card-version (new version form: rate, premiums, effective from, reason; shows the old rate and % change)
                       pages/rate-revision (bulk % increase for a plaza)
shared                 standard-price-preview (used by the unit form: "Standard rent PKR … / month", "Standard sale price PKR …")
```
Old versions have no edit or delete action anywhere. Money right-aligned, `tabular-nums`, money pipe.

## 8. Tests

- Standard amount: plain, corner only, road-facing only, both (additive), zero premiums; rounding to 2 dp at midpoints (…5 rounds away from zero).
- Version selection by date: before the first version (none), on a boundary day, between versions, future-dated version not used early.
- New version closes the previous one; back-dated or overlapping `EffectiveFrom` → 409 `ratecard_effective_from_invalid`.
- Immutability: no update/delete endpoint (405/404); direct SQL `UPDATE`/`DELETE` blocked by the trigger.
- Bulk revision creates one new version per key and nothing else.
- `PricingPolicy`: agreed ≥ standard OK; below without reason → 400; below without `Pricing.ApproveDiscount` → 403; with both → snapshot holds variance, reason, approver.
- No rate card / external property → quote `HasRate = false`, snapshot without standard.
- Isolation: tenant B cannot read tenant A's rate cards; a rate cannot reference another tenant's plaza, floor or category.

## 9. Checklist

### Backend
- [ ] `RateCard` entity + config + migration + RLS predicate + immutability trigger
- [ ] `RateCardService` (create, new version, bulk revision, current, history)
- [ ] `IStandardPriceCalculator` + `PricingPolicy` + `PricingSnapshot` owned type (unused until M08 / M11, tested now)
- [ ] Endpoints (§6) + validators + audit; permissions `RateCards.View/Manage`, `Pricing.ApproveDiscount`
- [ ] Dev seeder: rent and sale rates for the demo plaza (two versions on at least one key, to show history)
- [ ] `below-standard` report — **with M11 / M08** (no agreements exist before them)

### Frontend
- [ ] Rate cards grid, history, new version, bulk revision
- [ ] Standard rent / sale preview on the unit form

### Tests
- [ ] §8 complete and green

## 10. Definition of Done
- [ ] Checklist complete (report item moves with M11 / M08), tests green
- [ ] No way to change or remove an old version through the app or plain SQL
- [ ] PROJECT_STATUS.md updated

## 11. Open points
- A version entered by mistake cannot be edited (D3). Proposal: allow **void** only for the latest version while no
  snapshot references it — the row stays visible, marked "Voided", and the previous version re-opens. Confirm, or the
  only fix is a further new version.
- Discounts: this spec lets a user holding `Pricing.ApproveDiscount` save a below-standard price directly. A two-step
  "request → approve by someone else" flow is not included; say if it is needed.
- Rent rate is per sq ft **per month**. Confirm (not per year).

## 12. Changelog
- 2026-10-01 — Spec written (Stage 1) from decisions D2–D6.

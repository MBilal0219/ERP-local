# M08 — Deals & Possession (outline)

**Status:** 🟦 Outline (scope + data model + rules only)  **Phase:** 2  **Depends on:** M04, M04b, M05, M07, M09  **Decisions:** D4, D5, D7, D8, D10

> Outline written on 2026-10-01 so that M04, M04b and M05 stay compatible. API, screens, tests and checklist are added
> when this module is scheduled.

## 1. Purpose

Selling a unit is a **Deal**: seller(s), buyer(s), a price with its pricing snapshot, a payment plan, and — when the
conditions are met — a transfer of ownership. Nothing about a sale is stored on the unit.

## 2. Scope

**In:** sale deals (company sells; a third-party owner sells through the company) · purchase deals (company buys) ·
parties and shares on each side · price with pricing snapshot · payment plan → obligations · ownership transfer ·
possession handover · amendment and cancellation.

**Out:** receipts and allocations (M09) · journal posting (M10) · leases (M11) · commissions (later).

## 3. Data model (tenant-owned)

```csharp
public enum DealType   { Sale = 1, Purchase = 2, Assignment = 3 }
public enum DealStatus { Draft = 1, Confirmed = 2, Completed = 3, Cancelled = 4 }
public enum DealSide   { Seller = 1, Buyer = 2 }

public class Deal : ITenantOwned
{
    public Guid Id { get; set; }  public Guid TenantId { get; set; }
    public string DealNo { get; set; } = default!;        // per-tenant sequence
    public DealType Type { get; set; }  public DealStatus Status { get; set; }
    public Guid UnitId { get; set; }
    public decimal SharePctSold { get; set; }             // decimal(7,4); 100 = the whole unit
    public DateOnly DealDate { get; set; }
    public PricingSnapshot Pricing { get; set; } = default!;   // Purpose = Sale: estimated (standard) and final (agreed) price — D4
    public DateOnly? OwnershipTransferredOn { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }  public Guid CreatedByUserId { get; set; }
}
public class DealParty : ITenantOwned       // sellers and buyers with their shares of the deal
{ public Guid Id; public Guid TenantId; public Guid DealId; public Guid PartyId; public DealSide Side; public decimal SharePct; }
public class DealScheduleLine : ITenantOwned   // payment plan: token, down payment, installments, balance
{ public Guid Id; public Guid TenantId; public Guid DealId; public int LineNo; public string Label; public DateOnly DueDate; public decimal Amount; public Guid? ObligationId; }
public class PossessionRecord : ITenantOwned   // D8
{ public Guid Id; public Guid TenantId; public Guid UnitId; public Guid PartyId; public DateOnly FromDate; public DateOnly? ToDate; public Guid? SourceDealId; }
```

## 4. Rules

1. **Price = snapshot (D4).** On confirmation the deal stores the rate card version, rate, area, premiums, **estimated price**
   (standard amount for `Purpose = Sale`, proportional to `SharePctSold`) and the **final agreed price**, with the variance.
   It is never recalculated; later rate changes do not touch it (D6).
2. **Discount rule (D5).** Final price below the estimate needs a reason and `Pricing.ApproveDiscount`.
   No rate card (external property) → agreed price only.
3. **Sellers must own what is sold.** Seller parties and shares are checked against M07 on the deal date.
4. **Schedule = price.** The schedule lines sum exactly to the agreed price. Confirmation creates one **Obligation** per line
   (receivable from the buyers when the company or its client sells; payable when the company buys) — D10.
5. **Ownership transfer** closes the sellers' `OwnershipRecord`s and opens the buyers' (shares total 100%, M07) in one
   transaction, linked to the deal. *When* it happens (confirmation / full payment / explicit step) is an open point.
6. **Possession is separate (D8).** Handover writes a `PossessionRecord` with its own date; it may come before or after
   the ownership transfer.
7. **Confirmed deals are not edited.** Changes go through an amendment (new snapshot, schedule difference as new
   obligations / reversals); cancellation reverses unpaid obligations and handles amounts already received (refund or
   forfeit — open point). Posted money is never edited (M09).
8. Buyer and seller role flags are set on the parties (M05).

## 5. Open points
- When does ownership move (see §4.5)? Resale before full payment? Token forfeiture, cancellation charges, pagri?
- Third-party sales: does the company record only its commission, or the full receivable on behalf of the owner?

## 6. Changelog
- 2026-10-01 — Outline written (Stage 1).

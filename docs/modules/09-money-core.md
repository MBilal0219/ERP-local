# M09 — Money Core: Obligations → Receipts → Allocations (outline)

**Status:** 🟦 Outline (scope + data model + rules only)  **Phase:** 2  **Depends on:** M05  **Decisions:** D10

> Outline written on 2026-10-01 so that M04b, M08 and M11 stay compatible. API, screens, tests and checklist are added
> when this module is scheduled.

## 1. Purpose

One money model for the whole product. Every amount someone owes is an **Obligation**; every payment is a **Receipt**
(or a Payment out); an **Allocation** says which receipt settled which obligation. Balances, ledgers, statements and
ageing are *computed* from these three — never typed or stored as editable numbers.

## 2. Scope

**In:** obligations (receivable and payable) raised by leases, deals and later modules · receipts and payments ·
allocations · advances (unallocated money) · reversal · party and unit balances · hand-off to the posting engine (M10).

**Out:** chart of accounts and journals (M10) · rent bills and slips (M14) · the business rules that *create* obligations
(M08, M11, M13).

## 3. Data model (tenant-owned; money `decimal(18,2)`)

```csharp
public enum MoneyDirection   { Receivable = 1, Payable = 2 }         // from the tenant's point of view
public enum ObligationStatus { Open = 1, Settled = 2, Cancelled = 3 } // derived from allocations; Cancelled by reversal only
public enum EntryStatus      { Posted = 1, Reversed = 2 }

public class Obligation : ITenantOwned
{
    public Guid Id { get; set; }  public Guid TenantId { get; set; }
    public MoneyDirection Direction { get; set; }
    public Guid PartyId { get; set; }  public Guid? UnitId { get; set; }
    public Guid ObligationTypeId { get; set; }           // master data (D1): Rent, Sale installment, Security deposit, Maintenance …
    public string SourceType { get; set; } = default!;   // "Lease" | "Deal" | …
    public Guid SourceId { get; set; }  public Guid? SourceLineId { get; set; }
    public DateOnly? PeriodFrom { get; set; }  public DateOnly? PeriodTo { get; set; }   // e.g. rent month
    public DateOnly DueDate { get; set; }
    public decimal Amount { get; set; }
    public ObligationStatus Status { get; set; }
    public Guid? ReversesObligationId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
public class Receipt : ITenantOwned       // money in; `Payment` mirrors it for money out
{
    public Guid Id; public Guid TenantId; public string ReceiptNo; public Guid PartyId; public DateOnly Date;
    public decimal Amount; public Guid PaymentMethodId /* master data */; public string? Reference;
    public EntryStatus Status; public Guid? ReversesReceiptId; public DateTimeOffset CreatedAt; public Guid CreatedByUserId;
}
public class Allocation : ITenantOwned
{ public Guid Id; public Guid TenantId; public Guid ReceiptId; public Guid ObligationId; public decimal Amount; public DateTimeOffset CreatedAt; }
```

## 4. Rules

1. **Balances are computed.** Obligation balance = Amount − Σ allocations. Party balance = Σ open obligations − unallocated
   receipts. No editable balance column anywhere.
2. **Posted is immutable.** Receipts, payments, allocations and obligations are never edited or deleted. A mistake is fixed
   by a **reversal** entry that points at the original; both stay visible.
3. **Allocation limits.** Σ allocations of a receipt ≤ receipt amount; Σ allocations to an obligation ≤ obligation amount;
   receipt and obligation must belong to the same party (or an explicit third-party payment rule, later).
4. **Advances.** The unallocated part of a receipt is the party's advance and can be allocated later.
5. **Idempotent creation.** An obligation is unique per (SourceType, SourceId, SourceLineId, PeriodFrom) so a re-run job
   never bills the same rent month or installment twice.
6. **Every financial event goes through `PostingService`** (M10): the journal must balance; posted journal entries are
   reversed, never edited. Until M10 exists the hook is a no-op interface, so M09 can ship first without rework.
7. **Lists that feed money are master data (D1):** obligation types and payment methods, not enums.
8. Owner-managed leases create **no** company obligation (D9).

## 5. Open points
- Allocation order when a receipt is not allocated by hand (oldest first? rent before maintenance?).
- Auto-netting an owner's maintenance charges against the rent paid out to them.
- Late-payment charges; partial-payment receipts for installments.

## 6. Changelog
- 2026-10-01 — Outline written (Stage 1).

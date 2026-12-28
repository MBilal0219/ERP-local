# Module 08: Purchasing (brass rods and raw material)

## Purpose
Buy brass rods of different types and other materials from vendors, receive them into stock as batches, and
keep each vendor's payable ledger correct automatically.

## Flow
```
Purchase order (optional) -> Goods receipt (GRN) -> Purchase invoice / bill -> Vendor payment
                                         \-> Purchase return (module 11)
```
For a small shop GRN and bill can be one screen ("Purchase") with a status DRAFT -> POSTED.

### Built 2026-12-28: order → GRN → bill
- **Purchase order** (`PurchaseOrders`, `PO-{FY}-`): vendor, deliver-to store, date, expected date, lines with agreed rate.
  Numbered on save; no stock, no voucher. Edited or deleted while no GRN (not even a draft) names it; closed when the
  rest is not wanted, opened again any time. Received and still-to-come per line come from posted GRN / purchase lines
  that name the order line (more than ordered is allowed).
- **GRN** = a purchase of kind `Grn` (`GRN-{FY}-`): lines with lot, expiry and weight slip, optionally against an open
  order of the same vendor and branch. Post: stock in at the line rate; voucher **GRV** Dr stock / Cr **Goods received,
  not billed** (`GRNI`). No charges, discount, tax or payment on a GRN. Cancel only while its stock is untouched and no
  live bill has its lines.
- **Bill** = a purchase of kind `Bill`: posted GRN lines of one vendor and branch; qty, unit and lot come from the GRN
  line, the bill types rate and discount, plus freight, charges, bill discount, tax and paid now. Each GRN line is on one
  live (draft or posted) bill at most. Post: no stock; voucher **PUV** Dr GRNI for the GRN value, Dr input tax, the rest
  (rate change and charges less discount) to **Purchase price differences**, Cr the vendor for the total. Batches are
  never revalued. Cancel reverses the vouchers and frees the GRN lines.
- New accounts `GRNI_AC` (other payables) and `PURCHASE_PRICE_DIFF_AC` (cost of sales) reach existing companies the first
  time a posting asks for them (the chart is topped up).
- Later: purchase returns (11), PO print, partial billing of a GRN line.

## Screen: Purchase
Header: vendor (party, type VENDOR), date, vendor bill no, branch, store, payment terms.
Lines: product, unit (KG for rods), qty, rate, discount, line amount; weight slip no. Extras: freight,
loading, other charges (spread over lines by value or weight into batch cost).
Footer: amount paid now (cash/bank), balance to vendor ledger.

## Tables
```
purchase_orders, purchase_order_lines              (optional)
purchases       id, tenant_id, branch_id, vendor_party_id, purchase_no, date, vendor_bill_no, status,
                subtotal, discount, freight, other_charges, total, paid_amount, paid_from_account_id,
                journal_entry_id
purchase_lines  id, purchase_id, product_id, unit_id, qty, factor, base_qty, rate, discount, amount,
                landed_cost_share, batch_id
vendor_payments id, tenant_id, vendor_party_id, date, amount, method (CASH | BANK | CHEQUE),
                account_id, reference, allocations (to purchases), journal_entry_id
```

## Posting (on POST)
Stock: one batch per line, `unit_cost = (amount + landed_cost_share) / base_qty`; stock ledger `GRN` in.

Journal (voucher type `PURCHASE`):
| Account | Dr | Cr |
|---|---|---|
| Inventory – raw brass (per product's inventory key) | landed value | |
| Vendor's own account (under Payables) | | total |
| Discount received | | (if shown separately) |

If paid now, a second voucher `CPAY`: Dr vendor account / Cr cash or bank.

Vendor payment later: Dr vendor account / Cr cash or bank. Vendor advance = payment with no bill; it simply
leaves a debit balance on the vendor account (same rule as eas-accounts: no separate advance account).

## Rules
- A posted purchase is not edited; it is reversed and re-entered (immutable pattern B) or unposted only if no
  stock from its batches has been used yet.
- Rate changes create a new batch; nothing revalues old batches.

## Build steps
1. Purchase screen with draft/post.
2. Landed cost spreading.
3. Vendor payment with allocation to bills.
4. Vendor ledger and payables ageing (reuse module 03 ledger view).

## Done when
Posting a 500 kg rod purchase on credit shows the stock batch, raises the vendor's balance, and the trial
balance still balances.

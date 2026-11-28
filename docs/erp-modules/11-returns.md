# Module 11: Returns (sales returns and purchase returns)

## Purpose
Take goods back from customers and send goods back to vendors, with stock, cost and ledgers corrected
automatically. This also fills a gap eas-accounts has (no debit/credit notes).

## Sales return (credit note)
- Pick the customer and preferably the original invoice; lines default to what was sold, with the same unit,
  rate and the batch cost used.
- Condition per line: GOOD (back to finished store, original batch cost), DAMAGED (to scrap store at scrap
  value), REWORK (to WIP).
- Settlement: reduce customer balance (default), refund cash, or replace.

Posting (voucher type `SALE_RETURN`):
| Account | Dr | Cr |
|---|---|---|
| Sales returns (contra income) | amount | |
| Customer's account (or Cash if refunded) | | amount |
| Inventory – FG / Scrap / WIP | cost returned | |
| Cost of goods sold | | cost returned |
If a damaged item's scrap value is below its cost, the difference goes Dr "Return loss" expense.

## Purchase return (debit note)
- Pick vendor and original purchase / batch; quantities cannot exceed what is still in that batch.

Posting (voucher type `PURCHASE_RETURN`):
| Account | Dr | Cr |
|---|---|---|
| Vendor's account | amount | |
| Inventory – raw | | batch cost |
| Purchase price variance | difference, if return rate ≠ batch cost | |

## Rules
- Return qty per line ≤ sold (or bought) qty minus earlier returns.
- Returns without an invoice allowed only with a right (permission) and a reason.
- Stock ledger: SALE_RETURN in / PURCHASE_RETURN out.

## Tables
```
sales_returns, sales_return_lines (invoice_line_id, condition, base_qty, rate, unit_cost, to_store_id)
purchase_returns, purchase_return_lines (purchase_line_id, batch_id, base_qty, rate)
```

## Done when
Returning 1 packet of 500 against an invoice puts 500 pcs back into the same batch cost, reduces the
customer balance, and the P&L shows the return under Sales returns.

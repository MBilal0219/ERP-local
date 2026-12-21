# Module 10: Sales

## Purpose
Sell finished goods (and trading items) in any unit, cash or credit, with the customer's ledger and stock
updated automatically and profit known per invoice.

## Flow
```
Quotation (optional) -> Sales order (optional) -> Delivery (optional) -> Sales invoice -> Receipt
                                                                     \-> Sales return (module 11)
```
Start with the invoice; quotation/order are later toggles (and the basis of a future POS).

## Screen: Sales invoice
Header: customer (party, type CUSTOMER; or "Walk-in cash customer"), date, branch, store, price list,
salesman. Lines: product, unit (PCS, PKT12, GROSS, PKT500, KG), qty, auto price from price list,
discount %, amount; batch (auto FIFO, can override). Footer: freight, discount, total, received now,
previous balance, new balance, credit limit warning.

## Tables
```
sales_invoices  id, tenant_id, branch_id, customer_party_id, invoice_no, date, price_list_id, status,
                subtotal, discount, freight, total, received_amount, received_account_id,
                cost_total, journal_entry_id
sales_lines     id, invoice_id, product_id, unit_id, qty, factor, base_qty, rate, discount, amount
sales_line_batches  id, sales_line_id, batch_id, base_qty, unit_cost    -- one line can use 2 batches
customer_receipts   id, tenant_id, customer_party_id, date, amount, method, account_id, reference,
                    allocations (to invoices), journal_entry_id
```

## Posting (voucher type `SALE`)
| Account | Dr | Cr |
|---|---|---|
| Customer's own account (or Cash for walk-in) | total | |
| Discount allowed | discount | |
| Sales income | | gross amount |
| Freight recovered / income | | freight |
| Output sales tax (`OUTPUT_TAX`) | | tax total |
| Cost of goods sold | batch cost total | |
| Inventory – finished goods | | batch cost total |

Received now: a second voucher `CREC` Dr cash/bank / Cr customer account.
Stock ledger: SALE out per batch at batch cost.

## Rules
- Credit limit check on the customer (warning or block, per tenant setting).
- Price below cost: warning.
- Posted invoices are reversed, not edited (or rebuilt only while no receipt is allocated).
- Old stock at new price: price from today's list, cost from the old batch, profit shown per line.
- Sales tax (Accounts → Sales tax, off by default): each line copies the rate of the invoice date (or the product's own Tax %; 0 = exempt) when saved, so a later rate change never touches it. Tax is on the line amount after its share of the bill discount. A walk-in pays the server's total, tax included. Purchases do the same and Dr input tax (`INPUT_TAX`); input tax is not part of the batch cost.

## Build steps
1. Invoice screen with unit conversion and price lookup.
2. FIFO batch allocation and COGS.
3. Posting + print (A4 and thermal, Urdu name support).
4. Customer receipt with allocation, customer ledger, receivables ageing.

## Done when
Selling 3 GROSS on credit lowers stock by 432 pcs, raises the customer's balance by the invoice total, and
the invoice profit equals sales minus batch cost.

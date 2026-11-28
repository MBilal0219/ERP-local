# Module 07: Batches, stores and stock ledger

## Purpose
Know how much stock exists, where, at what cost, and keep old-price stock and new-price stock apart, so you
can sell old stock at the new price and still see the true profit.

## Ideas
- A **batch (lot)** is created every time stock comes in: purchase (GRN), production output, scrap
  recovery, opening stock. It carries its own **cost per base unit** and date.
- The **sale price is not stored on the batch**. Sale price comes from the price list (module 05). So "old
  stock sold at new price" is automatic: cost from the old batch, price from today's list. Profit per line =
  price − that batch's cost.
- Issue order is **FIFO by default** (oldest batch first), with manual batch choice allowed on the sale line.
- Optional: keep `last_purchase_price` on the batch for reports ("bought at 1,950/kg, now 2,200/kg").

## Tables
```
stores            id, tenant_id, branch_id, name (Raw store, Factory floor, Finished store, Scrap yard)
batches           id, tenant_id, product_id, batch_no, source_type, source_id, received_date,
                  unit_cost (per base unit), qty_in_base, expiry (null), notes
stock_ledger      id, tenant_id, branch_id, store_id, product_id, batch_id, doc_type, doc_id, doc_line_id,
                  date, qty_in, qty_out (base unit), unit_cost, value_in, value_out
stock_balances    (optional cached table, rebuilt from stock_ledger; never the source of truth)
```
`doc_type`: OPENING, GRN, PURCHASE_RETURN, PROD_ISSUE, PROD_OUTPUT, SCRAP_RECOVERY, SALE, SALE_RETURN,
SCRAP_SALE, TRANSFER_OUT, TRANSFER_IN, ADJUSTMENT.

## Rules
- Stock ledger and money journal are written in the **same database transaction** by the same document post.
- No negative stock per batch (setting per tenant to allow it for urgent sales, with a warning).
- Transfers between stores or branches move qty and cost, with no profit.
- Stock adjustment (count difference) posts: Dr/Cr inventory account, opposite side `STOCK_ADJUSTMENT`
  expense.

## Accounting for stock (perpetual)
| Event | Dr | Cr |
|---|---|---|
| Opening stock | Inventory (RAW / FG / SCRAP) | Opening balance equity |
| Adjustment gain | Inventory | Stock adjustment |
| Adjustment loss | Stock adjustment | Inventory |
| Branch transfer | Inventory (to branch) | Inventory (from branch) |

## Build steps
1. Stores per branch.
2. Batch creation helper used by GRN, production and opening stock.
3. Stock ledger writer + FIFO picker.
4. Stock report by product / batch / store with value; batch drill-down.
5. Stock transfer and stock count screens.

## Done when
A product bought at two prices shows two batches; a sale of more than the first batch takes the rest from
the second, and the sale line shows both costs.

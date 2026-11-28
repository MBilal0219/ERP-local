# Module 12: Scrap and by-product sales (brass sand, chips, raw brass)

## Purpose
Brass chips, sand and rejected pieces come out of production. They are stocked by kg and sold at a lower
price to scrap vendors. Track the kg, the value, and the money.

## Where scrap comes from
- Production scrap recovery (module 09) at the tenant's scrap valuation rate per kg.
- Damaged sales returns (module 11).
- Manual "scrap receipt" (e.g. sweeping floor sand weighed at month end), Dr Inventory – scrap / Cr Scrap
  recovered (other income) or Cr WIP.

## Scrap sale screen
Buyer (party type SCRAP_BUYER, or an existing vendor: one person, one account), date, lines: scrap product,
kg (gross, tare, net), rate per kg, amount; received now.

Posting (voucher type `SCRAP_SALE`):
| Account | Dr | Cr |
|---|---|---|
| Buyer's account (or Cash) | amount | |
| Scrap sales (other income) | | amount |
| Scrap cost (expense) | stock value | |
| Inventory – scrap | | stock value |

If the scrap buyer is also the rod vendor, the sale can be set off against what you owe: post the scrap
sale to the same party account and their payable goes down automatically.

## Tables
```
scrap_sales, scrap_sale_lines (product_id, gross_kg, tare_kg, net_kg, rate, amount, batch_id, unit_cost)
scrap_rates  id, tenant_id, product_id, rate_per_kg, valid_from   -- valuation price for recoveries
```

## Reports
Scrap generated vs sold (kg), scrap stock value, scrap income per month, scrap % of rod used.

## Done when
Selling 50 kg of chips reduces scrap stock by 50 kg and shows the income under Other income in the P&L.

# Module 09: Production and costing (rod -> mora mechanism / nozzle)

## Purpose
Turn brass rods and parts into finished products, record labour and scrap recovered, and know the real cost
of every piece made.

## Flow
```
Production order (product, planned qty, BOM version)
  -> Material issue   (rods out of raw store into work in progress)
  -> Labour entry     (operation, worker or contractor, pieces or hours)
  -> Output receipt   (good pieces into finished store, rejected pieces)
  -> Scrap recovery   (chips / brass sand weighed into scrap store)
  -> Close order      (actual cost per piece calculated, variance vs standard)
```
Simple mode for a small factory: one "Production entry" screen per day with issue, output and scrap together.

## Tables
```
production_orders    id, tenant_id, branch_id, product_id, bom_id, order_no, planned_qty, status
                     (DRAFT | IN_PROGRESS | CLOSED), started_at, closed_at
production_issues    id, order_id, product_id, batch_id, base_qty, unit_cost, value
production_labour    id, order_id, operation, employee_id or contractor_party_id, qty_pieces, hours,
                     rate, amount, payroll_link (if paid by piece rate in payroll)
production_outputs   id, order_id, product_id, good_qty, rejected_qty, batch_id (created)
production_scrap     id, order_id, scrap_product_id, kg, value_per_kg (scrap valuation price)
production_overheads id, order_id, basis, amount
```

## Costing
Actual cost of the order = materials issued (batch costs) + labour + overhead applied
− value of scrap recovered (at the scrap valuation price set per tenant, e.g. current chips rate).
Cost per good piece = actual cost / good qty. That becomes the new finished goods batch's `unit_cost`.

## Postings
| Step | Dr | Cr |
|---|---|---|
| Material issue | Work in progress | Inventory – raw brass |
| Labour (own staff) | Work in progress | Production labour applied (cleared by payroll's wages expense) |
| Labour (contractor / karigar) | Work in progress | Contractor's own account (under Payables) |
| Overhead applied | Work in progress | Overhead applied |
| Scrap recovered | Inventory – scrap | Work in progress |
| Output received | Inventory – finished goods | Work in progress |
| Close with leftover | Production variance (expense) | Work in progress (or reverse) |

Stock ledger: PROD_ISSUE out of raw store, PROD_OUTPUT and SCRAP_RECOVERY in.

## Reports
Order cost sheet, cost per piece trend, material yield (kg of rod per 100 pieces), scrap % per product,
labour productivity per worker.

## Build steps
1. Production order with BOM explode (suggested issue quantities).
2. Issue screen with FIFO batch pick.
3. Labour entry (links to payroll piece rate).
4. Output + scrap entry; batch creation at actual cost.
5. Close and variance.

## Done when
Issuing 42 kg of rod, recovering 6 kg chips and receiving 1,000 mechanisms produces a finished batch whose
cost per piece matches the cost sheet, and WIP returns to zero.

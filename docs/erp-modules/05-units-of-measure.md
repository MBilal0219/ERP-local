# Module 05: Units of measure and packing

## Purpose
Sell and buy the same product in pieces, dozen packets (12), gross packets (144), packets of 500, or by kg,
and always know stock in one base unit.

## Rules
- Each product has **one base unit** in which stock is kept (usually `PCS`; for brass rod and scrap: `KG`).
- Every other unit is a **conversion to the base unit** for that product:
  `PKT12 = 12 PCS`, `GROSS = 144 PCS`, `PKT500 = 500 PCS`.
- Weight-based selling of a piece item uses the product's **weight per piece** (grams), e.g. a mora
  mechanism of 38 g: 1 kg ≈ 26.3 pcs. Selling by kg on a piece item converts with that figure, and the
  invoice keeps both the kg and the piece count. Allow the user to type actual weighed kg and calculated pcs.
- Prices are set per product per unit (packet price is not always 12 × piece price). If missing, the default
  price = base price × factor.
- Quantities in base unit are stored as decimals (3 places) so kg works.

## Tables
```
units                 id, tenant_id, code (PCS, KG, PKT12, GROSS, PKT500, METER), name, kind (COUNT | WEIGHT | LENGTH)
product_units         id, product_id, unit_id, factor_to_base, is_purchase_default, is_sale_default,
                      barcode, is_active
                      unique (product_id, unit_id)
product_unit_prices   id, product_id, unit_id, price_list_id (RETAIL | WHOLESALE | DEALER), price, valid_from
```

## Transaction lines store
`unit_id`, `qty` (as typed), `factor` (copied at the time), `base_qty = qty × factor`, `rate` (per typed unit).
Stock and costing only use `base_qty`. Copying the factor protects old invoices if the conversion changes.

## Build steps
1. Units master (seed PCS, KG, PKT12, GROSS, PKT500).
2. Product unit grid on the product form.
3. A shared `convertToBase(productId, unitId, qty)` helper used by purchase, sale, return, production.
4. Price per unit per price list.

## Done when
Selling 2 GROSS reduces stock by 288 pcs and the invoice prints "2 Gross (288 pcs)".

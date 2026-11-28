# Module 06: Products, variants and bill of materials

## Purpose
A well-defined product list: raw materials (brass rod types), components, finished goods (mora tap
mechanism, nozzles), scrap items (brass sand / chips, raw brass), and services. Same shape in different
sizes is one product family with variants.

## Product types
| Type | Example | Bought | Made | Sold | Base unit |
|---|---|---|---|---|---|
| RAW | Brass rod 12 mm, Brass rod hex 17 mm | yes | no | rarely | KG |
| CONSUMABLE | Washers, rubber seals, packing boxes | yes | no | no | PCS |
| SEMI_FINISHED | Turned body before polishing | no | yes | no | PCS |
| FINISHED | Mora mechanism 1/2", nozzle 3/4" | no | yes | yes | PCS |
| SCRAP | Brass chips (burada), brass sand, rejected pieces | no | by-product | yes | KG |
| TRADING | Items bought and resold as is (brother's branch) | yes | no | yes | PCS |

## Variants
- `product_families` hold the shape (e.g. "Mora mechanism heavy").
- `products` are the sellable variants with attributes: size (1/2", 3/4"), weight per piece, finish
  (plain, chrome), rod type used. Each variant has its own SKU, prices, BOM and stock.
- Attributes are data (`attribute`, `value`) so new measurements need no code change.

## Bill of materials (BOM)
Each made product has a versioned BOM:
```
bom_headers  id, product_id, version, output_qty (e.g. 100 pcs), is_active, valid_from
bom_lines    id, bom_id, component_product_id, qty, unit_id, scrap_expected_qty   -- e.g. 4.2 kg rod -> 0.6 kg chips
bom_labour   id, bom_id, operation (cutting, turning, threading, polishing, assembly), rate_type (PER_PIECE | PER_HOUR), rate
bom_overhead id, bom_id, basis (PER_PIECE | PERCENT_OF_MATERIAL), value      -- electricity, machine wear
```
Standard cost per piece = (material + labour + overhead − expected scrap value) / output qty. This is the
"labour cost + brass + other raw material" price your friend wants for a mora.

## Tables
```
product_categories id, tenant_id, parent_id, name
product_families   id, tenant_id, category_id, name, description
products           id, tenant_id, family_id, sku, name, name_ur, type, base_unit_id, weight_per_piece_g,
                   attributes (json), is_batch_tracked, reorder_level, is_active,
                   inventory_account_key (INV_RAW | INV_FG | INV_SCRAP ...), branch_ids (which branches use it)
```

## Branches
Your friend's branch and his brother's branch sell different products. A product is visible to a branch only
when that branch is listed, so each branch sees its own catalogue on the same tenant.

## Build steps
1. Category, family, product CRUD with variant attributes.
2. Product unit grid (from module 05).
3. BOM editor with versioning and a live "cost per piece" preview.
4. Import from Excel for the initial product list.

## Done when
Opening "Mora mechanism 1/2" shows its units, prices, current BOM and calculated cost per piece.

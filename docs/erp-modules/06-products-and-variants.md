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

## Built (2026-12-11): steps 1–2, products and their units
Follows eas-accounts' M172 item units (UOM_ItemSetting / UOM_ItemUnit), which is the reference here.
- **Categories** form a tree ("Finished goods › Mora mechanisms"). A name is unique under its parent; a category under itself
  or under one of its own sub-categories is refused.
- **Families** are one shape in many sizes. A family's category becomes its products' category, and changing it moves them too.
- **Products** have SKU and name (both unique per company), an Urdu name, a type, a family and/or category, a base (stock) unit,
  a weight per piece in grams, a reorder level, batch tracking (used from module 07), notes, attributes as name = value rows,
  and branches.
  - A product ticked for some branches is seen only by them; with none ticked, every branch sees it.
- **Unit grid**:
  - The base unit is always a row and is never overridden.
  - A *standard* row uses the master's factor. It can have its own factor for this product ("1 MON = 42 KG"), but only when
    the master unit allows a product override. An own factor equal to the master's is not counted as an override.
  - A *packing* is the product's own unit ("PKT500 = 500 Pcs", "Carton = 4 PKT500"). It is defined by a unit, or by a packing
    listed above it. Its name may not be a unit of measure.
  - Packings and own factors keep a **fixed** factor, as in the units master. A packing defined by MON uses this product's MON.
  - **Weight ↔ count** units convert only through the weight per piece. At 38 g a piece, 1 KG = 26.3157894737 Pcs; a KG item
    can likewise be counted in pieces.
  - There is one default purchase unit and one default sale unit; when none is chosen, it is the base unit.
- **Prices:** each unit has a Retail, Wholesale and Dealer price. A price left empty is the base unit's price × factor
  (module 05 step 4). `valid_from` is not kept for now; the audit log has every change.
- **`convertToBase`** (module 05 step 3) is `ProductService.ConvertToBaseAsync`, at `GET api/products/{id}/convert?unitId=&qty=`.
  - It returns the factor (lines copy it), the base quantity (3 decimals), the text "2 Gross (288 Pcs)", and the rate per
    typed unit on each price list.
  - This meets module 05's done-when for the conversion: 2 Gross = 288 Pcs.
- **Saving** a product keeps each unit's id: standard rows are matched by unit, packings by name. Until stock and documents
  exist (modules 07–10), a removed row and a deleted product are really deleted. Those modules will add an "in use" guard
  that switches a used row off instead.
- **Where it lives:**
  - Pages: Products → Products (`/app/products/items`) and Categories & families (`/app/products/catalog`).
  - API: `api/products`, `api/products/categories`, `api/products/families`.
  - Tables: `ProductCategories`, `ProductFamilies`, `Products`, `ProductAttributes`, `ProductBranches`, `ProductUnits`,
    `ProductUnitPrices` (RLS 010).
  - Tests: `ProductsTests`.
- **Not yet:**
  - Step 3, the BOM editor: built, see below.
  - Step 4, import from Excel: built, see below.
  - The stock account key (`INV_RAW`, `INV_FG`…), which comes with module 07 stock.

## Built (2026-12-11): step 3, bill of materials
Follows eas-accounts' footwear BOM (PRD_BomMain, PRD_BomAdditionalRate): a versioned recipe per made product.
- **Who has one:** semi-finished and finished products. A product with BOM versions cannot change to another type.
- **Versions:** v1, v2, … per product. The first version is in use; a later one is history until "Use this version".
  The version in use can be deleted only when it is the last one. Production (module 09) will block deleting a version it used.
  `valid_from` is not kept; the audit log has every change.
- **Output:** what the quantities make, in the product's base unit ("100 Pcs").
- **Materials:** any product but scrap, in one of its own units (4.2 KG rod, 2 Dozen washers). The base quantity comes from the
  unit grid, so a later change to a factor or the weight per piece is used at once. A line may name the scrap it leaves
  ("0.6 KG brass chips"), in the scrap product's base unit.
- **Labour:** an operation (cutting, turning, threading, polishing, assembly…) paid per piece (rate × output) or per hour
  (rate × hours for the whole output).
- **Overheads:** per piece (value × output) or a % of the material cost.
- **Cost rate:** a new product field, the cost of one base unit, typed by hand until purchases (module 08) keep it.
- **Standard cost** = material + labour + overhead − scrap value; **cost per piece** = ÷ output (4 decimals, amounts 2).
  - A material that is made and has a BOM in use costs that BOM's cost per unit; any other material costs its cost rate.
  - Scrap is valued at the scrap product's cost rate (the chips rate).
  - A missing cost is counted as 0 and named ("Brass rod 12 mm has no cost rate").
- **Loops** (a body made from the mora it is part of) are refused on save and on "Use this version".
- **Guards:** a product used as a material or scrap cannot be deleted, and a unit used by a BOM line cannot be removed from
  the product's grid (switch it off instead).
- **Live cost:** the editor sends its rows to `POST api/products/{id}/boms/preview` 300 ms after a change; the server works out
  the cost with the same rules a save uses.
- **Where it lives:**
  - Page: Products → a product → Bill of materials (`/app/products/items/{id}/bom`). The product page shows the cost per
    piece of the version in use.
  - API: `api/products/{id}/boms` (list, get, preview, create, update, activate, delete).
  - Tables: `ProductBoms`, `ProductBomLines`, `ProductBomLabour`, `ProductBomOverheads` (RLS 011); `Products.CostRate`.
  - Tests: `BomTests`.
- **Done when** is met: MM-H-050 shows its units, prices, the BOM in use and its cost per piece (61.10 for 4.2 KG rod at
  1,500, 0.6 KG chips back at 900, turning 3 and electricity 0.5 per piece, for 100 Pcs).
- **Not yet:** nothing of this module's build steps; step 4 is below.

## Built (2026-12-11): step 4, import from Excel
eas-accounts has no Excel import to follow, so this one runs every row through the product form's own checks.
- **Template** (`GET api/products/import/template`, "Download template"):
  - Products sheet: one product per row. SKU, name, type and base unit are needed. The other columns are the Urdu name,
    category, family, weight per piece, cost rate, the retail, wholesale and dealer prices of the base unit, reorder level,
    batch tracked, branches, attributes ("Size = 1/2\"; Finish = Chrome"), notes and active.
  - Units sheet: more units and packings of a product, by SKU, in order. "Dozen" is a unit of measure. "Box, 12, Dozen" is
    the product's own packing. Each has its own prices and can be the default purchase or sale unit.
  - A Help sheet, and a Lists sheet with the company's types, units, categories, families and branches. The Type, Base unit
    and Yes/No columns have drop-downs from it.
- **Preview** (`POST api/products/import/preview`, on choosing the file): checks every row and saves nothing.
  - Rows to fix are listed with every problem and the row number, including problems from their Units sheet rows.
  - A SKU that already exists is "already there" and left alone, so the same file can be uploaded again after fixes.
  - Shows the categories (path "Finished goods > Valves", levels split by › or >) and the families it will create. A new
    family goes under the category of its first row.
  - Types may be written as "Raw material" or "Finished goods". A unit may be its code or its name ("Piece" = Pcs).
- **Import** (`POST api/products/import`): reads the file again and creates the new categories, families and products in one
  transaction, or nothing while any row has a problem.
  - One audit entry for the file (`product.imported`, with the SKUs) instead of one per product.
  - At most 2,000 products and 5 MB a file.
- **Where it lives:** Products → Import from Excel (`/app/products/items/import`, Products.Manage); `ProductImportService`
  (ClosedXML); tests `ProductImportTests`.

## Planned (2026-12-18): variants under one product
**Owner's decision:** a colour, size or finish is a **variant of one product**, not a product of its own. eas-accounts
(M231) saves every colour × size as its own item (3 colours + the original = n+1 items); that is used only as information,
not copied. Today here, too, each variant is its own `Products` row in a family; this section replaces that for variants.

**Shape**
```
Product  "Mora mechanism heavy"        one row in the product list, with the total stock and "6 variants"
├─ Variant  Red  · 1/2"    SKU MM-H-RD-12   own barcode(s)
├─ Variant  Blue · 1/2"    SKU MM-H-BL-12
└─ Variant  Red  · 3/4"    SKU MM-H-RD-34   own price, weight, BOM (only where it differs)
```
- **Product** keeps everything shared: name, Urdu name, type, category, base unit and unit grid, default prices, default
  BOM, batch tracking, branches.
- **Variant** has its attribute values, its own SKU and barcodes, and optional overrides: price per unit and price list,
  weight per piece, cost rate, BOM. An override left empty uses the product's value.
- **Stock lives on the variant** (store × product × variant × batch), because the company must know how many red and how
  many blue it holds. Screens show it under the product: the product's stock is the sum of its variants.
- **Every product has at least one variant.** A product without colours or sizes has one hidden *default variant*, so stock,
  purchase, sale, return, production and BOM lines always point at a variant and there is one code path, not two.

**Attributes (company masters)**
- `variant_attributes` (Colour, Size, Finish…) and `variant_attribute_values` (Red, Blue; 1/2", 3/4"), made once and used
  by every product. A value can carry a short code for SKUs and barcodes (RD, BL, 12, 34).
- On the product form the user picks the attributes and values; the ERP makes every combination, and combinations that do
  not exist can be switched off. Adding a value later adds only the new variants.
- The existing `ProductAttributes` rows stay: they are descriptive specifications (rod type, thread), not variants.

**Entering stock**
- Opening stock, purchase and stock receive show a **grid** for a product with variants (colour across, size down); the user
  types the quantity per cell and one save puts it all under the one product.

**Scanning, sale and return**
- A variant's barcode points at the variant (module 06b). Scanning the red barcode puts the product **and** its red variant
  on the sale line with no question.
- On a return the scan picks the same variant, and the ERP checks the variant was on that invoice.
- Choosing the product by hand opens a small colour × size picker with each variant's stock.
- Reports total by product and open down to the variant.

**Tables (planned)**
```
variant_attributes         id, tenant_id, name, sort_order, is_active
variant_attribute_values   id, tenant_id, attribute_id, value, code, sort_order, is_active
product_variant_attributes product_id, attribute_id, sort_order          -- which attributes a product uses
product_variants           id, tenant_id, product_id, sku, is_default, weight_per_piece_g?, cost_rate?, bom_id?,
                           is_active, sort_order                         unique (tenant_id, sku)
product_variant_values     variant_id, attribute_id, value_id            unique combination per product
product_variant_prices     variant_id, product_unit_id, price_list, price -- overrides only
```
Stock ledger, batches, stock document lines, purchase lines and sale lines get a required `variant_id` next to
`product_id`.

**Families and existing data**
- Families stay as a grouping of related but different products. A **"Combine into one product with variants"** action
  turns a family whose products differ only by attributes into one product with variants, moving their stock and history.
- Migration: every existing product gets its default variant, and every stock, purchase, sale and BOM row gets that
  variant's id. Local data is demo data only; DevSeed then seeds a product with colour and size variants.

**Build steps**
1. Attribute masters, `product_variants` with the default variant, migration of existing rows.
2. Product form: pick attributes, generate and edit variants, overrides.
3. Variant on every line: stock, purchase, sale, return; the variant picker; the quantity grid.
4. Reports by product with variant drill-down; "Combine into one product with variants".
5. Barcodes per variant come with module 06b step 1.

## Built (2026-12-18): variants step 1, attribute masters and the default variant
- **Colours & sizes** (`/app/products/variants`, in the default sidebar under Inventory › Product setup): attributes with their
  values, form on the left, list on the right. Values can be typed several at once ("Red, Blue, Black"). Each value has a code
  for SKUs and barcodes; left empty it is made from the value ("1/2\"" → `12`, "Light blue" → `LIGHTBLUE`), at most 10 letters
  or digits, unique within the attribute.
  - A value some variant uses cannot be removed (switch it off); an attribute any variant uses cannot be deleted.
  - Renaming a value or swapping codes keeps the value's id, so variants keep it.
- **Default variant:** every product has one, carrying the product's SKU (it follows a SKU change). The product page's data
  lists the variants (`variants`); the form shows them from step 2.
- **Variant on every stock row:** `StockBatches`, `StockLedger`, `StockDocumentLines`, `PurchaseLines` and `SaleLines` have a
  required `VariantId`. Lines take the product's default variant for now (step 3 lets a line choose). FIFO, the stock pick
  and a count's book quantity work per variant; `GET api/stock/pick` takes an optional `variantId`.
- The product form's descriptive attributes are now called **Specifications** (rod type, thread), so they are not confused
  with variants.
- **Where it lives:**
  - API: `api/products/variant-attributes` (list, create, update, delete; Products.View / Products.Manage).
  - Tables: `VariantAttributes`, `VariantAttributeValues`, `ProductVariants`, `ProductVariantValues` (RLS 018); migration
    `ProductVariants` gives every existing product its default variant and fills `VariantId` on old rows.
  - Code: `Modules/Products/Variants` (`VariantAttributeService`, `VariantLookup.VariantForLineAsync`).
  - Tests: `VariantTests`; the frontend spec `variant-attributes.spec.ts`.

## Built (2026-12-18): variants steps 2–4, colours and sizes on every line
- **Product form → Colours & sizes** (a saved product; saved on its own with **Save variants**):
  - Pick up to 3 attributes ("Varies by") and their values; every combination is a row. A new row switched off is not created.
  - Each row: SKU (empty = `{product SKU}-{value codes}`, e.g. `MM-H-050-RED-12`), Active, and overrides: weight per piece,
    cost, retail, wholesale and dealer price per base unit. Empty = the product's value (shown as the placeholder).
  - A variant with stock or documents shows **in use**: it keeps its colour and size (those values cannot be unticked) and
    can only be switched off. Up to 500 variants per product.
- **Rules on a line** (same in the browser and the server):
  - A product with active colours or sizes needs one on every line (`product_variant_required`); a product without them
    uses its hidden default variant.
  - A unit sold by weight uses the variant's own weight (1 KG of 80 g pieces = 12.5 Pcs). The variant's own price × the
    unit's factor replaces the product's price on that list; the variant's cost fills a purchase or opening rate.
- **Sale, purchase and stock documents** (opening, transfer, count):
  - A **Colour / size** select appears next to the product when it has variants. On a sale it shows each variant's stock in
    the store; batches are filtered to the chosen variant; FIFO and the stock check work per variant.
  - **Scan or type a code** box (any USB or Bluetooth scanner): the SKU of a product or a variant adds the line with the
    right colour and size, or adds one more to the same line.
  - **Grid** (purchase, opening, transfer): quantities for many colours and sizes at once, as a colour × size matrix when
    the product varies by two attributes; each quantity becomes its own line.
  - A count's "Add everything in this store" makes one line per variant.
- **Seeing it:** the products list has a **Variants** count; Stock on hand has a **Colours & sizes** column (and search
  finds variant SKUs); a product's stock page lists stock per variant and each batch's colour / size; sale, purchase and
  stock document pages show the variant under the product.
- **Combine into one product with variants** (step 4), on the product form of a product without colours or sizes:
  - Pick what they differ by, then tick the other products (same type and base unit; its family first) and give each its
    colour / size (guessed from the name). This product gets a variant too, for its own stock.
  - Each ticked product becomes a variant: it keeps its SKU (so its printed codes still scan), its stock, batches and every
    document line move to the variant (units matched by code and size), and its own weight, cost and base prices are kept
    as overrides where they differ. The ticked products are then deleted; the audit log (`product.combined`) keeps them.
  - Refused when a product has a BOM or is a material of one, when a product already has colours or sizes, or when its
    documents use a unit this product does not have with the same size. Rename the product afterwards if its name still
    names one colour or size.
- **Not yet:** BOM per variant (production, module 09, keeps one BOM per product); returns (the scan will pick the same
  variant and check it was on the invoice) come with the returns module; barcodes per variant with module 06b step 1.
- **Where it lives:**
  - API: `PUT api/products/{id}/variants`, `POST api/products/{id}/combine`, `GET api/products/lookup?code=`,
    `GET api/products/{id}/convert?variantId=`, `GET api/stock/products/{id}/variants`, `GET api/stock/pick?variantId=`;
    every line request takes `variantId`, every line item returns `variantId`, `variantSku`, `variantName`.
  - Code: `Modules/Products/Variants` (`ProductVariantService`, `ProductCombineService`), `ProductService.FactorFor`;
    frontend `products/data-access/variants.ts`, `products/components/code-scan`, `products/components/variant-grid`,
    `products/pages/product-form/product-variants` and `combine-products`.
  - Tests: `VariantTests` (VariantsEndToEnd, CombineFamily); frontend `variants.spec.ts`.

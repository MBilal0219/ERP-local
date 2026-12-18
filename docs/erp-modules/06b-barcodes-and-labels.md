# Module 06b: Barcodes, QR codes and labels

## Purpose
Today the brass works counts goods into a bag and hands them over. Nothing carries a code. This module gives every
company a complete barcode and QR setup from day one, so that when a business starts labelling, scanning or printing
codes on invoices, the ERP is already ready. The same setup must suit any business the ERP will serve: a shop that sells
to retail chains, a factory that labels bags and cartons, a store with racks, an office that tags assets.

Three promises:
1. **Every type.** The ERP can draw and read every common barcode and 2D code, and picks the right one by default.
2. **Any printer.** Labels come out sharp and scannable on an A4 laser, a sticker sheet, a thermal label roll or an
   80 mm receipt printer.
3. **The user decides.** What a label shows, its size, which code type, and on which screens and documents codes appear
   are all settings the company changes itself, with a live preview. Nothing is hard-coded per customer.

eas-accounts builds a barcode from the department and prints it with `window.print()`. That idea (a code built from a
rule) is kept, and grown into number rules, templates and printer profiles.

## The one rule
**A code is only a key.** It holds one unique value (an item's code, a batch number, a document number). Name, price
and stock are always read from the ERP by that key, never printed into the code and trusted later. A price change
therefore never needs new labels.

## 1. Code types
All types are drawn by one renderer, `bwip-js` (MIT, 100+ types, all GS1 forms, SVG output). The table is the default
per use; any type in the renderer can still be chosen in a template.

| Type | Default for | Why |
|---|---|---|
| Code 128 | Item, pack, batch, rack/bin, gate pass labels | Every scanner and printer reads it; letters and digits |
| EAN-13 / UPC-A | Goods sold to retail chains | What chains ask for; needs a GS1 company prefix |
| EAN-8 | Very small retail items | Short EAN |
| ITF-14, GS1-128 | Cartons and shipments | Carries GTIN, batch, qty and date as GS1 fields |
| QR Code | Invoices, challans, quotations, asset tags, any label read by phone | Phone cameras read it; holds a link |
| Data Matrix (and GS1 Data Matrix) | Laser marking on brass parts, very small labels | Smallest 2D code; reads even when worn |
| Code 39, Codabar, PDF417, Aztec | Only when a machine or customer asks | Supported, never the default |

The renderer is told the type's own rules, and the ERP never lets a user break them: the check digit is computed, the
quiet zone (blank margin) is kept, the bar width never goes below what the printer's DPI can print, and only dark on
light is allowed.

## 2. What gets a code
A new table `barcodes` holds every code the company uses. One thing can have several codes; one code means one thing.

```
barcodes   id, tenant_id, target_type, target_id, unit_id?, qty, code, symbology,
           source (Generated | Supplier | Manual), is_primary, is_active, created_at, created_by
           unique (tenant_id, code)
```

`target_type` is one of: `Variant` (a product's variant, module 06 "variants under one product"; a product without
colours or sizes has its default variant; with `unit_id` for a pack, e.g. a dozen or a carton, and `qty` = how many base
units it holds), `Batch`, `Store` (a rack or bin), `Party`, `Employee`, `Asset`, `Custom`. Documents (invoice,
challan, voucher) do not get rows: their QR is built from the document number when printed.

- **Several codes per item.** The company's own code, the supplier's code, and one per pack. Scanning a carton code
  adds 12 pieces when the carton holds 12.
- **One code per variant.** The red and the blue variant each have their own code. Scanning the red one puts the product
  and its red variant on a sale or return line at once; the product still counts as one product.
- **Lookup.** `GET api/barcodes/lookup?code=` returns what the code points at (type, id, name, unit, qty) in one call.
  Every scan in the ERP uses it.
- Codes that were printed are deactivated, not deleted, so an old label still says what it was.

## 3. Number rules (settings)
The company sets how new codes are made, per target type:

- **Pattern** from tokens: `{PREFIX}`, `{CATEGORY}`, `{FAMILY}`, `{BRANCH}`, `{YEAR}`, `{SEQ:6}`, `{CHECK}`. Example
  `EAS-{CATEGORY}-{SEQ:5}` gives `EAS-TAP-00012`. The editor shows the next code live.
- **EAN-13.** With a GS1 company prefix the ERP makes real GTINs (prefix + item number + check digit). Without one it
  uses the in-store range (numbers starting `2`), which is valid for the company's own scanning but not for chains;
  the screen says so.
- **When.** Make a code automatically when an item, pack or batch is created, or only when asked. Existing items get
  codes in one go from the settings screen.
- Codes are unique per company; a typed or supplier code that is already used is refused with the item it belongs to.

## 4. QR content and the company logo
A QR template chooses what the QR holds:
- **The code only** (same key as a barcode).
- **A link**, e.g. `https://<company domain>/v/<document no>` to verify an invoice, or a GS1 Digital Link for an item.
- **Text built from fields**, e.g. `{SKU} | {BATCH} | {DATE}`.
- **Contact card** (vCard) for visiting cards and shop labels.

**Logo in the middle of the QR (owner's request, 2026-12-18).** When the company has a logo (company setup gets a logo
upload in step 1), a QR can show it in its centre:
- QR codes repair up to 30% damage at the highest error correction level (H). A logo is "damage", so with a logo the
  error correction is forced to H, and the logo covers at most 20% of the QR's area, centred, on a white pad with a
  small margin. The user moves a size slider; it stops at the safe limit.
- Logos go only inside QR codes. Barcodes and Data Matrix put the logo beside the code on the label, never inside.
- On a thermal printer (black only) the logo is turned to black and white first, and the preview shows exactly that.
- **Scan test.** Before every print and on every template save, the ERP reads its own rendered code back
  (browser `BarcodeDetector`, with `zxing-wasm` where the browser lacks it). If it does not read, or reads a different
  value, printing is blocked with the reason ("Logo too big for this size: make it smaller or the QR bigger").

## 5. Label templates (designer)
A template is one label's design. The designer looks like the sidebar designer: a list on the left, the label on a
canvas in the middle with a mm grid, properties on the right, and a live preview with a real item.

- **Size** in mm (presets: 50×25, 38×25, 40×30, 60×40, 100×50, 100×150; or any size). **Sheet layout** for A4 sticker
  sheets (columns, rows, gaps, margins; presets for common sheets) or **roll** (one label at a time, gap between).
- **Elements**, placed by drag and arrow keys, snapped to 0.5 mm: code (barcode or QR), field text, fixed text, logo,
  line, box. Field text binds to: name, Urdu name, SKU, unit/pack, qty, price list price, batch no, date, store,
  company name, branch phone, or a product attribute (colour, size).
- **Text** has size, weight, alignment, max lines and shrink-to-fit. Urdu fields use the app's Urdu font and right to
  left.
- Built-in starter templates (item label, pack label, carton, batch, rack/bin, asset tag, QR sticker) are copied into
  the company on first use, then edited freely. A template in use can be duplicated but not deleted.
- Each template has a **target type** (what it can print) and a **default printer profile**.

## 6. Printer profiles (settings)
A profile describes one printer, per branch:

| Field | Values |
|---|---|
| Kind | A4 sheet, label roll, receipt roll (58 / 80 mm) |
| DPI | 203, 300, 600 (A4 is treated as 600) |
| Offset | x / y in mm, to fix a printer that prints a little off; a "print calibration page" button helps set it |
| Method | Browser print (step 3); raw ZPL / TSPL through a small local print agent (later, only if needed) |

Browser print uses exact `@page` sizes in mm and draws codes as SVG, so they stay sharp at any DPI. The bar width is
rounded to whole printer dots for the chosen DPI, which is what keeps cheap thermal printers readable.

## 7. Printing from anywhere
One shared piece does all printing: `LabelPrintService.print(template, rows)`, where each row is a target and how many
labels. Every place below just calls it.

- **Standalone screen "Print labels"** (the owner's main ask): pick anything (items, packs, batches, racks, parties, or
  type free text), set how many of each, choose template and printer, see the sheet preview, print. A **quick code**
  box makes a single barcode or QR from typed text, for a bag sticker in seconds.
- **Buttons on existing screens:** product form and list (selected items), purchase receipt and stock receive (labels
  for the received qty, one per bag or per piece), batch view, store racks, production output.
- **QR on documents:** sales invoice, challan, quotation, voucher. A **placements** setting per document type says
  whether it carries a QR, what it holds and where (header right, footer), and the A4 and thermal prints follow it.
- A print log (who printed which labels, how many) is kept for batches and serial labels.

## 8. Scanning
- **Scanners act as keyboards.** A shared `scanInput` directive tells a scanner from typing (characters arrive under
  ~30 ms apart and end with Enter) and calls the lookup. It is used on the sales and purchase line entry, stock
  receive, stock count and the item search.
- **Scan anywhere.** Scanning on any screen with no field focused opens what the code points at (like Ctrl+K).
- **Phone camera.** A scan button opens the camera on phones and tablets (same detector as the scan test), for
  godown work and stock counts.
- Settings: the scanner's prefix/suffix, and what a scan of an unknown code does (ask to link it to an item, or warn).
- Recommended hardware for customers: a **2D imager scanner** (reads 1D and QR, from screens too) and a 203 or 300 DPI
  thermal label printer.

## 9. Permissions and menu
| Permission | Allows |
|---|---|
| `Barcodes.View` | See codes on items; scan lookup (every user with any stock or sales page has it through those pages) |
| `Barcodes.Print` | The Print labels screen and print buttons |
| `Barcodes.Manage` | Settings: number rules, templates, printer profiles, placements; edit an item's codes |

Pages in the menu catalog: **Print labels** (`Barcodes.Print`) and **Barcode settings** (`Barcodes.Manage`). The module
is part of Products (module 06); its pages show when Products is on. Changes publish `barcodes.changed` on the live
hub so open screens and printers' templates update at once. Saves of rules, templates and profiles are audited.

## 10. Settings screen
One page, **Barcode settings**, with tabs (spartan `hlm-tabs`): **General** (default types per use, GS1 prefix, logo use),
**Number rules**, **Templates** (list → designer), **Printers**, **Documents** (placements), **Scanning**. Every tab has
its own Save and shows a live sample of what it changes. All dropdowns are `app-entity-select`; nothing new is
hand-built where a helm component exists.

## Build steps
Each step is its own branch, tested, and merged only on the owner's word.

0. **First:** variants under one product (module 06, planned 2026-12-18), because codes belong to variants.
1. **Codes on items.** `barcodes` table with RLS, lookup API, number rules, codes on the product form (several per
   variant, per pack), generate for existing items. Company logo upload in company setup. Shared `app-barcode` component
   (bwip-js, SVG) with the scan test.
2. **Templates.** Label template table, built-in starters, the designer with live preview, QR content and logo rules.
3. **Printing.** Printer profiles, `LabelPrintService`, the Print labels screen with quick code, print buttons on
   product, purchase receipt, stock receive and batch screens, print log.
4. **QR on documents.** Placements setting; QR on the sales invoice, challan and voucher prints (A4 and thermal), with
   the verify link page.
5. **Scanning.** `scanInput` directive on line entry, stock count and search; scan anywhere; phone camera scan.
6. **Later, only if asked:** raw ZPL/TSPL print agent, serial number per piece, GS1 carton labels with SSCC.

## Built (2026-12-18): step 1 — codes on items

- **Data:** `Barcodes` table (target type and id, product, pack unit and qty, code unique per company, type, source,
  primary, active), `BarcodeSettings` (one row per company) and `CompanyProfiles` (the company logo). Row-level
  security script `019_barcodes`. Live topic `barcodes.changed`.
- **Permissions:** `Barcodes.View`, `Barcodes.Print`, `Barcodes.Manage`. Changing the logo needs `Settings.Manage`.
  Until the print screen exists (step 3), `Barcodes.Print` is listed on the Barcode settings page.
- **API:** `GET api/barcodes/lookup?code=` checks codes first, then a product's or variant's SKU; a pack's code returns
  its unit and qty. Also `GET/POST api/products/{id}/barcodes`, `PUT api/barcodes/{id}` (primary, active),
  `POST api/barcodes/generate`, `GET/PUT api/barcodes/settings`, `POST api/barcodes/settings/preview` and
  `GET/POST/DELETE api/company/logo`. The logo can be PNG, JPEG or WebP, up to 512 KB; the type is checked from the
  file's bytes, and SVG is refused.
- **Number rules:** tokens {PREFIX} {SKU} {CATEGORY} {FAMILY} {UNIT} {YEAR} {SEQ:n} {CHECK}; a pattern needs {SKU} or
  {SEQ}. EAN-13 is made from the GS1 prefix, or "20" for the in-store range, plus the running number and a check digit.
  Check digits are added for EAN, UPC and ITF codes. A code must be unique against other codes and against other
  variants' SKUs. "Auto on create" makes a code when a product or variant is saved.
- **Screens:**
  - **Products → Barcode settings**, with two tabs:
    - **General:** barcode type, GS1 prefix, logo in QR codes on or off, logo size (5–20%), and upload or remove the
      company logo.
    - **Number rules:** pattern with token buttons, prefix, next number, auto on create, and "Make codes for all items".
    - A sample card shows the next code, and a QR code with the logo with a **Check it scans** button.
  - **Product form → Barcodes section:** every code with a preview, its colour or size, pack and source. You can make
    a code primary, switch it off, make a code by the rule, or add a typed or supplier's code in any type.
- **Rendering:** the shared `app-barcode` component draws codes with bwip-js, which loads only when a page needs it.
  For a QR code with the logo it uses error correction H, and the logo sits on a white pad covering at most 20% of the
  area. "Check it scans" reads the code back with BarcodeDetector, or with zxing-wasm served from `/vendor`. The SPA's
  CSP allows `'wasm-unsafe-eval'` for that reader.
- **Scanning:** the scan box on sale, purchase and stock lines now asks the barcode lookup. A pack's code adds a line
  in that pack.

## Built (2026-12-18): step 2 — label templates and designer

- **Data:** a `LabelTemplates` table with RLS script `020_label_templates`. Each template has a name (unique in the
  company), what it prints, its width and height in mm, the design as JSON, the starter it came from, a default flag
  and an in-use flag. The design holds the paper (a roll, or an A4 sheet with columns, rows, gaps and margins), the
  thermal flag and the elements. Saves and deletes are audited and publish `barcodes.changed`.
- **Elements** are placed in mm:
  - **Code:** any barcode type. A QR or Data Matrix holds the item's code, a link, text built from fields
    ({SKU} {BATCH} {DATE}…), or a contact card. A QR can carry the logo.
  - **Field:** name, Urdu name (right to left), SKU, code, colour/size, unit, pack, qty, the three prices, batch, date,
    store, company, branch phone, or any attribute.
  - **Text**, **logo**, **line** and **box**.
- **Rules** (`LabelRules`; the designer shows the same ones as you edit):
  - A label is 10–300 mm wide and high, with at most 60 elements, all inside the label.
  - A QR or Data Matrix is at least 8 × 8 mm; barcode bars are at least 4 mm high.
  - Only a QR code can carry the logo.
  - Text is 4–72 pt on 1–6 lines.
  - On a sheet, the labels must fit the page.
- **Defaults:** the first template of a kind becomes its default. The only active template of its kind stays the
  default. A default cannot be deleted while other templates of its kind exist. (In step 3, templates that have been
  printed with will be kept as well.)
- **Starters:** item label (50×25), pack label (50×25), carton (100×50), batch (60×40), rack/bin (100×50), asset tag
  (50×25) and QR sticker (40×30). The company makes its own copy and edits that.
- **API:**
  - `GET/POST api/labels/templates`
  - `GET/PUT/DELETE api/labels/templates/{id}`
  - `POST …/{id}/duplicate`
  - `GET api/labels/starters`
  - `GET api/labels/data?variantId=&productUnitId=` returns what a label prints for an item and pack: name, SKU, the
    pack's code and price, the latest batch, company and so on. Without a variant it uses an item that has a code.
- **Screens:**
  - **Barcode settings → Templates** shows each design previewed with a real item. It has New template (pick a starter
    or Blank), Edit, Duplicate and Delete.
  - **Designer** (`/app/products/barcodes/templates/:id`):
    - Left: an Add palette and the list of elements.
    - Middle: the label on a mm grid with zoom. Drag to move; the corner handle resizes; everything snaps to 0.5 mm.
      Arrow keys move 0.5 mm (Shift: 5 mm), Alt + arrows resize, and Delete removes.
    - Right: properties of the chosen element, or of the label itself: size presets, roll or A4 sheet presets with
      grid, gaps and margins, thermal, default and in use.
    - A scan box swaps the preview item.
    - Saving checks the rules, then reads every code back (with the logo) and refuses to save one that does not scan.
- **Rendering:** the shared `app-label-view` draws a label at its real size in mm, black on white. Step 3 printing will
  use it too.
  - Codes fill their box: bars stretch evenly and the digits are printed as text.
  - Text shrinks to fit.
  - With thermal on, the logo is turned black and white, so the preview matches the print.

## Built (2026-12-18): step 3, printing

- **Printers** (Barcode settings → Printers): a profile per printer with name, branch (or all branches), paper (label
  roll, A4 sheet, 58 / 80 mm receipt roll), resolution (203, 300 or 600 dpi; A4 is treated as 600), offset across and
  down (±10 mm), default for its branch, in use and remarks. The first printer of a branch becomes its default; there
  is one default per branch. Each card has **Calibration page**: a frame with 5 mm ticks and a centre cross, printed
  with the offset, to correct a printer that prints a little off.
- **Template printer:** the designer has a Printer choice (Branch default, or one printer). A print starts with the
  template's printer, else the branch's default, else the all-branches default.
- **Print labels** (`/app/products/print-labels`, Inventory menu, `Barcodes.Print`):
  - Add items with the product picker, by scanning a code, or as a quick code (any text printed as Code 128).
  - Each line has its colour / size, pack and number of labels; up to 2,000 labels at a time.
  - Template and printer choices, and a live preview of the first page.
  - Opened with `?source=product|purchase|stock|batch&id=`, the lines are filled for you: a product's variants; a
    purchase's or stock document's lines with one label per unit received (1–1,000 each); a batch with its batch no.
  - **Print** opens the browser's print with the exact page size (`@page`), one page per roll label or the A4 grid
    with its margins and gaps. Bars are rounded to whole printer dots, so thermal labels scan.
  - **Recent prints** lists who printed what, with which template and printer.
- **Print buttons:** product form, purchase detail, stock document detail, and each batch row on a product's stock page.
- **Print log:** every print is stored (template, printer, source, labels, items, summary, who and when) and raises an
  audit event and notification. The browser cannot report a cancelled print, so a cancelled dialog is logged too.
- **Templates that have printed** show a Printed badge. They cannot be deleted (409 `label_template_printed`); they
  can be switched off instead.
- **API:**
  - `GET/POST api/labels/printers`, `PUT/DELETE api/labels/printers/{id}`
  - `GET api/labels/print/rows?source=&id=`
  - `POST api/labels/print/data` (1–300 rows)
  - `POST api/labels/print/log`, `GET api/labels/print/log?sourceId=&take=`
- **Permissions:** `Barcodes.Print` can print and read templates and settings without `Barcodes.View`; printers are
  managed with `Barcodes.Manage`.

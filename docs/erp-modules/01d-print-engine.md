# Module 01d: Print engine (letterhead, print settings, PDF)

## Purpose
Every document the ERP prints (vouchers and sale invoices today; purchase, returns, challans and reports later) must come
out the same way: with the company's letterhead, on the paper the company chose, as a browser print or as a PDF file
that can be saved or shared. Before this module, each screen built its own HTML in the browser
(`voucher-print.ts`), so a voucher and an invoice looked different and there was no PDF.

Three promises:
1. **One renderer.** The server builds the printed HTML for every document. The browser print and the PDF use the same
   HTML, so what is printed and what is shared are identical.
2. **The company decides.** The letterhead, the paper (A4, A5, 80 mm or 58 mm roll), the title, the copies, the
   signature lines, the terms and the footer are settings per document, with a live preview. Nothing is hard-coded
   per customer.
3. **Urdu prints correctly.** The Urdu company name uses Noto Nastaliq Urdu, which ships with the app, so it prints
   the same on every PC and in every PDF, even if Windows has no Urdu font.

## 1. Letterhead
Stored on the company profile (`CompanyProfiles`), one per company:

| Field | Max | Notes |
|---|---|---|
| PrintName | 150 | Name on paper; the company name when empty |
| NameUr | 150 | Urdu name, printed right-to-left in Nastaliq |
| Tagline | 150 | Under the name |
| Address | 300 | Several lines allowed |
| Phone, Email, Website | 50 / 150 / 150 | Email is checked |
| Ntn, Strn | 30 each | Tax numbers, printed when present |
| LetterheadUpdatedAt | | Set on save |

The logo is the one already uploaded for barcodes and labels (`/app/products/barcodes`); it is embedded in the HTML as
a data URL. A branch line is printed only when the document's branch is not the head office.

## 2. Print settings per document
Table `PrintDocumentSettings` (tenant-owned, RLS script `023_print_settings.sql`), one row per company and kind:

```
PrintDocumentSettings  id, tenant_id, kind (Voucher | SaleInvoice), paper (A4 | A5 | Thermal80 | Thermal58),
                       copies (1-3), title?, show_logo, show_urdu_name, signatures (up to 4, '|'-joined),
                       terms (1000), footer (200), updated_at, updated_by
                       unique (tenant_id, kind)
```

- A missing row means the defaults: A4, one copy, logo and Urdu name on, default signatures (Voucher: Prepared by /
  Checked by / Approved by; Sale invoice: Received by / Authorised signature).
- A title equal to the default is stored as empty, so a later change of the default reaches the company.
- A voucher's default title is its type's name (Cash payment voucher, Cash receipt voucher, ...).
- Validation on the server: paper must be known, copies 1-3, title up to 60, up to 4 signatures of up to 40 characters
  each, `|` in a signature becomes `/`.

## 3. Layouts
`PrintLayout` writes the page (CSS, `@page` rule, letterhead, copies) and `PrintDocuments` writes the body.

- **A4 / A5**: letterhead at the top, title and document box, line table with right-aligned numbers, totals, amount
  in words ("Rupees thirty-seven thousand seven hundred only", lakh / crore style), terms, signature lines, footer.
  A reversed voucher carries a stamp: "Reversed by X - reason" or "Reversal of Y".
- **Thermal (80 / 58 mm)**: one narrow column, no table borders, the same content in short form. The page length is
  measured: the height of the tallest copy plus 4 mm, so the roll is cut right after the document.
- **Copies**: each copy is a `.copy` block; on A4 / A5 each copy starts a new page.
- Money is printed `#,##0.00`, dates `dd-MMM-yyyy` in Asia/Karachi. All text is HTML-escaped.

## 4. Browser print and PDF
- **Browser print**: the API returns `{ html, paper, fileName }` as JSON (the HTML is never served as an ERP page).
  The frontend opens a window synchronously on the click (so pop-up blockers allow it), writes the HTML, waits for
  fonts and images, sets the thermal page length, then calls `print()`.
- **PDF**: headless Chrome through PuppeteerSharp 26.3.0 (`ChromiumPdfRenderer`, a singleton).
  - Uses the installed Chrome, Edge or Chromium (or `Print:ChromePath`); downloads Chromium only when none is found.
  - One browser, at most 3 pages at a time.
  - Requests are intercepted: the Urdu font is served from `https://print.assets/fonts/NotoNastaliqUrdu.ttf` with
    `Access-Control-Allow-Origin: *`, `data:` URLs pass, every other request is aborted. The document's own scripts
    are off; the renderer only waits for `document.fonts.ready` and measures the thermal height.
  - The file name is the document number (`INV-2627-00003.pdf`).

## 5. API
All under `api/print`.

| Method and path | Who | Returns |
|---|---|---|
| GET / PUT `letterhead` | Settings.Manage | Letterhead |
| GET `settings`, PUT `settings/{kind}` | Settings.Manage | Settings per document |
| POST `preview`, POST `preview/pdf` | Settings.Manage | Sample document with unsaved settings and letterhead |
| GET `vouchers/{id}`, `vouchers/{id}/pdf` | Accounts module + Vouchers.View | Printed voucher |
| GET `sales/{id}`, `sales/{id}/pdf` | Sales module + Sales.View | Printed invoice |

Every save is audited (`LetterheadSaved`, `PrintSettingsSaved`) and announced on the live topic `print.changed`, which
also raises a bell notification for users with Settings.Manage. The old `api/accounts/vouchers/{id}/print` stays for
now.

## 6. Screens
- **Administration → Print settings** (`/app/settings/print`, Settings.Manage). Tabs: Letterhead, Voucher, Sale
  invoice (`?tab=`). Each document tab has the paper toggle, title, copies, logo and Urdu switches, signature lines,
  terms and footer. A live preview beside the form redraws 350 ms after a change, with unsaved values; "Sample PDF"
  downloads the same preview as PDF. Save all / Discard changes, a dot on tabs with unsaved changes, a toast on every
  save and error.
- **Print and PDF buttons** (`app-print-actions`) on the voucher page and the sale invoice page, with a spinner while
  working and a toast when done or failed.

## 6b. Document designer (print templates)
Companies design their own documents on a free page, like a drawing app, with no code. Built 2026-12-19
(`feature/print-designer`). It replaced the first, block-based designer on the same branch.

**Template + data = the document.** Three parts are kept apart (all in `Modules/Printing/Canvas/`):
- **Template** (`CanvasTemplate`): the page (format, orientation, size and margins in mm) and a flat list of
  elements. Each element stands alone: id, type, name, x / y / w / h in mm from the top-left of the printable area, turn,
  locked, hidden, an optional group, its text and its style. The list order is the layer order (last on top).
- **Data** (`CanvasData`): named values (`doc.number`, `company.name`, `customer.name`...) and lists that tables repeat
  (`items` for invoices, `lines` for vouchers). Text holds placeholders such as `{{doc.total|money}}`; filters are
  `money`, `number`, `qty`, `upper` and `words`. Today the data is **sample data** (`CanvasSamples`): the company's real
  letterhead and logo with made-up documents in five variants (normal, long names and text, many rows, big amounts,
  optional fields empty) and a seed for new numbers and rows. Binding real documents is the next phase.
- **Renderer** (`CanvasRenderer`): one server-side engine draws the page as HTML for the designer and for headless Chrome
  (PDF). **Edit** mode draws every element exactly where it sits on one sheet (a table shows the rows that fit its box).
  **Print** mode cuts the page into zones at each table. The table flows at least as tall as its box, what is under it
  moves down, a long table carries on to the next page and repeats its heading row, and the last zone is kept together.
  A page number prints in the `@page` margin box nearest to where it was placed (top / bottom × left / centre / right).
  A roll (80 / 58 mm) prints as long as its content.

**Element types**: text (also heading, paragraph, label, English, Urdu, Arabic, multiline and placeholder from the
library), box, circle, line, image (company logo or an uploaded PNG / JPEG / WebP / GIF, made smaller when big), barcode
(Code 128, EAN-13; built server-side as SVG), QR (error correction L / M / Q / H), table, page number, signature.
Fonts: Sans, Serif, Mono, Narrow, Urdu (Noto Nastaliq, bundled) and Arabic (Noto Naskh Arabic when installed, else
Segoe UI / Traditional Arabic; not bundled yet). Urdu and Arabic set the text right to left.

**Tables**: the list they repeat; columns with an English heading, an optional Urdu heading under it, what each row shows
(for example `{{qty|qty}} {{unit}}`), width, alignment, number format (text, number, money, quantity) and right-to-left
for Urdu values; add, remove, reorder; heading colours, size and bold; row text size and colour; stripes; borders (grid,
rows, outer, none), border colour and thickness; cell padding.

**Pages**: A4 (210 × 297), A5 (148 × 210), 80 mm and 58 mm rolls, and custom (40-1000 × 40-2000 mm); portrait or
landscape (rolls stay upright); margins 0-40 mm. Changing the page fits the design to the new printable area, so nothing
falls off. On a roll the designed length only gives room to design on.

**Ready designs** (`CanvasStarters`): Sales invoice, Voucher, Blank letterhead and Empty page. Each is drawn for the
chosen page: the A4 layout is scaled for A5 and custom sheets, and rolls have their own receipt layouts. Every element in
them can be edited. **Reset** puts a template back to its ready design on its page.

**Templates** (table `PrintTemplates`, tenant-owned + RLS 024; the design is validated JSON in `Design`; a row from the
old designer reads as an empty page). A company keeps up to 30, each with its own name (unique, at most 60
characters). Each document keeps a default template (`PrintDocumentSettings.TemplateId`). A template that is a
document's default is not deleted (400 `print_template_in_use`). **Real prints still use the built-in design** of
§1-§4 until documents are bound to templates (owner's decision, 2026-12-19).

Checks on save and on every render (`CanvasTemplates.Validate`): at most 300 elements, ids of letters, digits, `-`
and `_` and unique, text up to 4,000 characters, colours as hex, images as data URLs of the four picture types (about
650 KB each, 3 MB in all), tables with 1-20 columns and a known list. Positions and sizes are kept on the page, and fonts,
borders and opacity are kept in range.

API (all Settings.Manage):

| Method and path | Returns |
|---|---|
| GET `templates` | List: name, document, page format, ready design, default for |
| GET `templates/meta` | Ready designs; per document the placeholders and lists |
| GET `templates/starters/{key}?format&orientation&width&height&doc` | A ready design on a page (Reset) |
| POST `templates` | New from `starter` + page (+ `doc` for an empty page), or `copyOf` |
| GET / PUT / DELETE `templates/{id}` | One template; save `name` + `design` |
| POST `templates/render` | `{ html }`: an unsaved design on sample data (`variant`, `seed`, `mode` Edit / Print) |
| POST `templates/render/pdf` | The same as a PDF, as it prints |

**Designer** (`/app/settings/print/templates/:id`):
- **Top toolbar**: undo / redo, zoom out / fit / in / 100 %, snapping on or off, page format, Edit / Preview, sample
  data variant and new sample data, Reset, Sample PDF. Save and Discard sit in the page header.
- **Left**: the elements library in four groups (Basic, Language, Business, Advanced). Click to add, or drag onto the
  page. **Layers**: top layer first; click to select (Ctrl for several), double-click to rename, eye and lock buttons,
  drag a row to reorder.
- **Centre**: the server's Edit page in a frame (swapped in place, no flash), with the handles drawn over it from the
  model. Click, Ctrl / Shift + click, or drag a box to select. Drag to move. Eight resize handles (Shift keeps the
  proportions on a corner) and a turn handle (sticks to right angles, Shift steps by 15°). Drag the lines between a
  table's columns to resize them. While dragging, the frame follows at once and is redrawn by the server about 0.2 s
  after the last change. **Smart guides**: edges and centres snap to the page and to other elements, with pink guide
  lines and equal-spacing marks; hold Alt to place freely, Shift for a straight move. The size shows under the selection.
- **Right**: properties of what is chosen. Position and size (X, Y, W, H in mm, turn, opacity); content with "Insert a
  field"; text (font, size, bold / italic / underline, colour, alignment, direction, vertical position, line height,
  letter spacing, padding, background); fill, corner radius, border or line (thickness, style, colour); picture (logo
  or upload, fit); barcode / QR settings; the table editor; arrange (align to the page, forward / backward / front / back,
  visible, locked, duplicate, delete). Several chosen: align edges / centres, space across / down, group / ungroup, lock,
  duplicate, delete. Nothing chosen: the template's name, document, page, orientation, size, margins and the shortcuts.
- **Preview** shows the PDF exactly as it prints (in a frame; the SPA's CSP allows `blob:` frames for it).
- **Keys**: Ctrl + Z / Y, Ctrl + C / X / V (the clipboard is kept in the browser, so elements paste into another template),
  Ctrl + D, Ctrl + A, Ctrl + G / Shift + G, Ctrl + ] / [ (Shift: front / back), Ctrl + L, arrows (Shift 5 mm), Delete,
  Esc, Ctrl + wheel / + / − / 0 for zoom, Ctrl + S. A toast confirms every action and error. Leaving with unsaved changes
  asks first (browser prompt).

The settings page has four tabs: Company details (with bank details), Templates (new from a ready design on a page or a
copy; design, rename, duplicate, delete), Sales invoices and Vouchers (each keeps its default template, with an Edit
template link). Print settings moved into Administration → Company setup with Branches and Series setup.

### Per document settings (built-in design)
**Per document** (`PrintDocumentSettings.Layout`, JSON; null = defaults):
- Margins small / normal / large (A4 6 / 10 / 16 mm, A5 5 / 8 / 12 mm).
- Body switches: amount in words; item codes and previous balance / total due (invoices); bank details box (text from
  Company details → Bank details).
- Footer: QR (company, document, date, amount; any phone camera reads it), space for the company stamp, page numbers
  ("Page 1 of 2" in the bottom margin; the count runs over all copies).
- Watermark (A4 / A5 only, off by default): the logo or a word (PAID, COPY), strength 2-40 %, size 10-100 % of the page
  width, angle -90 to 90. Printed once per page (fixed), drawn on each sheet in the preview.

**Blank letterhead**: the preview can show the letterhead alone ("Blank letterhead"), and **Blank letterhead PDF**
downloads it (A4 when the document prints on a roll), for the company's own letters.

Under Company details and Templates the preview switches between invoice, voucher and blank letterhead.

## 7. Tests
- `PrintLayoutTests`: invoice content and escaping, copies, thermal layout, settings validation, and a real PDF from
  Chrome for A4 and 80 mm that must start with `%PDF` and embed Noto Nastaliq Urdu.
- `PrintSettingsTests`: save and read back, two companies never see each other's settings, validation errors (400),
  Viewer gets 403, preview HTML and preview PDF.
- `PrintDesignTests`: ready designs pass their own checks and round-trip, bad designs refused, colour / preset / table in
  the page, custom letterhead positions and A5 scaling, watermark once per page and never on rolls, margins, page
  numbers, QR, stamp, bank box and body switches, blank letterhead.
- `PrintSettingsTests.Templates`: ready designs and placeholders (`meta`), new from a ready design on A5 and from a copy,
  starters for Reset, save with a moved element and an Urdu text, bad colour and clashing name 400, render on the
  company's letterhead (Edit and Print), default per document and in-use delete refused, the other company sees nothing,
  Viewer 403. `Preview`: also a designed template as a PDF on A4 and on an 80 mm roll.
- `CanvasTests`: every ready design on every page stays on the page and renders; page sizes and landscape; placeholders
  and filters; the sample variants; edit draws elements where placed (turn, Urdu right to left, hidden left out); print
  lets the table grow and moves what is under it down, repeats the heading, Urdu headings; page numbers in the margin
  box; bad templates refused or clamped; Code 128 and EAN-13 by the book.
- Frontend: `rollRule` spec; `canvas-geometry` spec (snapping, equal gaps, resize of a turned box, turn, align,
  distribute, keeping on the page, fitting to another page, column widths).

## 8. Later
- Choose bank details from the cash & bank accounts instead of typing them.
- Bind real documents to their default template (the module fills a `CanvasData` from its document; the Print / PDF
  buttons then use the template), and let the user type sample values.
- Bundle Noto Naskh Arabic for Arabic text.
- More documents on the same engine: purchase, returns, delivery challan, cash / bank book, reports.
- Test thermal browser print on a real 80 mm printer.

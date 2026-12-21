# Module 01d: Print engine (letterhead, print settings, PDF)

## Purpose
Every document the ERP prints (vouchers and sale invoices today; purchase, returns, challans and reports later) must come
out the same way: with the company's letterhead, on the paper the company chose, as a browser print or as a PDF file
that can be saved or shared. Before this module, each screen built its own HTML in the browser
(`voucher-print.ts`), so a voucher and an invoice looked different and there was no PDF.

Three promises:
1. **One renderer.** The server builds the printed HTML for every document. The browser print and the PDF use the same
   HTML, so what is printed and what is shared are identical.
2. **The company decides.** Every document and report is a band report the company designs itself (Crystal Reports
   style), with several templates per report (A4, A5, 80 mm, 58 mm) and one letterhead. Nothing is hard-coded per
   customer.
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
| LetterheadDesign | | JSON: the designed letterhead (§2d); null = the ready letterhead |

The logo is the one already uploaded for barcodes and labels (`/app/products/barcodes`); it is embedded in the HTML as
a data URL. A branch line is printed only when the document's branch is not the head office.

## 2. Band reports
Built 2026-12-20 (`feature/band-reports`). It replaced the free-canvas document designer of PR #12: the owner found a
drawing app too complex and asked for a simple Crystal Reports-like designer. Code: `Modules/Printing/Reports/`.

### 2a. The model (`ReportModel.cs`)
- **Report** (`ReportPack`): the data source it is built on (`Source`), 1-8 **templates**, and up to 10 **prompts**
  (values asked when printing, used as `{{ask.key}}`: gate pass no., driver).
- **Template** (`ReportTemplate`): name, **active** tick (switched off = never prints), **default** ★ (exactly one;
  the first active non-empty one when the marked one cannot print), paper (A4, A5, Thermal80, Thermal58), orientation,
  margin (3-25 mm; rolls 0-8), theme, accent colour, "print the letterhead" (A4 / A5 only), and its bands. A template
  with nothing on it never prints (no blank paper).
- **Bands**, in page order: **Top** (once), per list (up to 3 lists) its **column headings** (repeated on every page
  unless switched off), up to 2 **group heads**, the **row** (once per entry), the **group totals**, then **Bottom**
  (once, after the lists, kept together) and the **page footer** (every page). A band is at least its height and grows
  with text that needs more room; "shrink" makes it only as tall as what it shows.
- **Groups** break a list on a field; a date field breaks on day, month or year (a ledger by month).
- **Elements** (`ReportElement`), placed in mm from the band's top-left: Text (may hold `{{field}}` placeholders),
  Field (one value: format Auto / Text / Number / Money / Qty / Date / Words / Upper, date format, decimals, blank when
  zero, prefix / suffix, and a total: Sum, Count, Avg, Min, Max over the group or list, or a running total in the row),
  Line (horizontal / vertical), Box, Image (company logo or an uploaded picture), QR, Barcode (Code 128, EAN-13), Page
  number (`Page {page} of {pages}`, printed in the page's bottom margin on the side it is placed). Look: font (theme,
  Sans, Serif, Mono, Narrow, Urdu Nastaliq), size, bold / italic / underline, colour, align, vertical position,
  direction, fill, border, rounding, padding, can grow; "show only if" a field has a value.
- **Themes**: Classic (ruled boxes, grey headings), Modern (accent headings, striped rows), Minimal (thin lines, small
  caps headings), Compact (small text, dashed rules; always used on rolls).
- **Date formats**: the software default `dd-MMM-yyyy` or one of 18 formats (`ReportFormat.DateFormats`).

### 2b. Data sources (`ReportSources.cs`)
| Source | Module | Fields | List |
|---|---|---|---|
| `sale-invoice` | Sales | doc.* (number, dates, payment, status, bilty, totals, previous balance, words…), customer.* | `items`: no, sku, name, nameUr, variant, qty, unit, rate, discount, amount |
| `voucher` | Accounts | doc.* (number, date, type title, narration, status: reversed / reversal of), totals | `lines`: no, code, account, narration, debit, credit, balance |
| `party-ledger` | Accounts | account.code / name / path, report.from / to, doc.opening / debit / credit / closing | `entries`: date, voucher, type, reference, narration, against, debit, credit, balance |

Every source also has the company's fields (company.*, branch.*, printed, printedBy). Values stay typed (decimal, date,
text) until printed. Sample data (normal or many rows) uses the company's real letterhead and logo.

### 2c. Storage and checks
- Table `PrintTemplates` (kept for RLS 024) now holds reports: Name (unique per company, 60), `Source`, `SystemKey`
  (the three default reports), `Design` (validated JSON). Migration `BandReports` dropped the old canvas rows and the
  old per-document columns.
- `PrintDocumentSettings` is now only Kind (Voucher, SaleInvoice, PartyLedger) + `ReportId` (null = the default report).
- Default reports (Sale invoice: A4 Modern ★, A5 Classic, 80 mm Compact, 58 mm off; Voucher: A4 Classic ★, A5; Party
  ledger: A4 Minimal ★ grouped by month with month totals, A5 off) are created on first use and cannot be deleted. A
  report a document prints with cannot be deleted either.
- `ReportRules.Validate` on every save and render: known source, unique ids, a field must exist in the source (or the
  band's own list, or a prompt), elements kept inside the band width, a running total only in a row (elsewhere Sum),
  colours as hex, pictures up to ~900 KB each and 3 MB in all, prompt keys `^[a-z][A-Za-z0-9]{0,23}$`.

### 2d. Letterhead design
Designed once at A4 content width (190 mm): a **header** band (first page), a **footer** band (every page) and the
**watermark** (none, a word up to 40 characters, or the logo; opacity 2-40 %, size 10-100 %, angle ±90°). A template
with the letterhead on prints it on A4, scales it down on A5 (CSS zoom) and never on rolls. Blank letterhead PDF on A4
or A5 for the company's own letters.

## 3. Rendering (`ReportRenderer.cs`)
- Elements of a band share one CSS grid cell and are placed by margins in mm, so a band grows with its text.
- A list is a table: the headings band is its `thead` (repeats on every page), each row a `tr` kept whole.
- Page footer and letterhead footer: a fixed block at the page bottom plus a spacer of the same height in the frame's
  `tfoot`, so content never runs under it. Page numbers use the `@page` margin box and `counter(page)` / `counter(pages)`.
- Rolls have no page size in CSS: the PDF renderer measures `.paper` and cuts the roll as long as the content (+4 mm);
  the browser print adds the same `@page` size after measuring.
- Money `#,##0.00` (rounding half away from zero), quantities without trailing zeros, amount in words lakh / crore.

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
| GET / PUT `letterhead`, POST `letterhead/pdf` | Settings.Manage | Details + design; blank letterhead PDF (A4 / A5) |
| GET `reports`, POST `reports` | Settings.Manage | The library (default reports created on first call); a new report |
| GET / PUT / DELETE `reports/{id}` | Settings.Manage | One report (`name` + `design`) |
| GET `reports/meta` | Settings.Manage | Sources with fields and lists, company fields, date formats |
| GET `reports/starter?source&paper&orientation&blank` | Settings.Manage | A template for a new tab: the ready design or blank |
| GET `reports/sample?source&size` | Settings.Manage | Sample values |
| POST `reports/preview`, `reports/preview/pdf` | Settings.Manage | An unsaved design's template on sample data |
| GET `assignments`, PUT `assignments/{kind}` | Settings.Manage | Which report each document prints with |
| GET `vouchers/options`; POST `vouchers/{id}`, `vouchers/{id}/pdf` | Accounts + Vouchers.View | Templates and prompts; the printed voucher |
| GET `sales/options`; POST `sales/{id}`, `sales/{id}/pdf` | Sales + Sales.View | Same for a sale invoice |
| GET `ledger/options`; POST `ledger`, `ledger/pdf` | Accounts + AccountReports.View | Same for an account's ledger (`accountId`, `from`, `to`) |

A print body is `{ templateId?, values? }` (null template = the default). A switched-off or empty template is refused
(400 `print_nothing_to_print`). Saves are audited (`print.report.saved` / `deleted`, `LetterheadSaved`) and announced on
`print.changed`.

## 6. Screens
- **Administration → Reports & print** (`/app/settings/print`, Settings.Manage). Tabs **Reports** and **Letterhead**
  (`?tab=letterhead`).
  - Reports: "Documents print with" (sale invoices, vouchers, party ledger), search, filters (module, paper, default /
    custom), a table with each report's templates (★ default, faded = off or empty), used by, updated; Design,
    Duplicate, Delete (not for default or in-use reports). **New report** opens the designer at once.
  - Letterhead: Edit / Preview (PDF), A4 / A5, undo / redo, Download PDF, Save. Header and footer bands with the same
    element tools as reports and the company fields; company details on the right; watermark below.
- **Report designer** (`/app/settings/print/reports/:id`, `new`):
  - Top bar: back, name, module (data source; fixed once saved), Edit | Preview, undo / redo, Save (Ctrl + S).
  - Template tabs: active tick, name, paper, ★ default; **+ Template**: copy the open one to a paper (fitted: positions,
    sizes and fonts scaled, rolls get Compact and no letterhead), the ready design, or blank.
  - Left: elements (Text, Urdu text, Field, Line, Box, Image, QR, Barcode, Page number) and the fields with search, by
    group (document, each list, company, asked when printing). Drag onto a band or click to add to the selected band. A
    list field dropped on its row also gets a column heading.
  - Centre: the bands with their labels; move and resize with the mouse (½ mm snap, Alt free), drag the line under a
    band to change its height, zoom. The letterhead's place is shown above Top.
  - Right: the selected element's options; a band's height, fill, shrink, and for a list its source list, repeated
    headings, groups (+ Group, date part) and remove; with nothing selected the template (name, paper, margin,
    orientation, theme, accent, letterhead) and "Ask when printing".
  - Preview: the template on sample data (normal / many rows) exactly as it prints, and Download PDF.
  - Keys: Ctrl + Z / Y, Delete, Ctrl + D, arrows (Shift 5 mm), Esc. A toast for every action and error.
- **Print and PDF** (`app-print-actions`) on the voucher, sale invoice and ledger pages: a click prints the default
  template; the arrow lists the other active templates (print or PDF). Prompts are asked in a dialog first.
- **Sales rules** show "Invoices print with" (the same choice as in Reports & print).

## 7. Tests
- `ReportEngineTests`: every default on every paper passes its checks, Fit, validation errors, a 40-row invoice (headings
  repeat, Urdu, letterhead, PAID watermark, page numbers, footer, words, printed time), rolls, ledger groups by month
  with totals, show-if, prefixes, prompts, Max with 0 decimals, date formats, number formats.
- `PrintSettingsTests`: library and default reports, letterhead save and design, real voucher / sale / ledger prints,
  options, A5 choice, prompt values, switched-off template refused, other company 404, PDFs when Chrome is present.
- Frontend: `reports.model.spec` (band order, replace a band, empty template, fit to a roll and landscape A5, date format
  previews, field labels); `rollRule` spec.

## 8. Later
- Reports for more modules (purchase, stock, cash / bank book, trial balance) as data sources.
- Move an element between bands by dragging (today through the Band dropdown).
- Bundle Noto Naskh Arabic; test browser print on a real 80 mm printer.

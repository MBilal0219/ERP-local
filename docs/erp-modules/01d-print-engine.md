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

## 6b. Print designer
The company's prints look branded without code: a ready design, adjusted a little. Built 2026-12-19 (`feature/print-designer`).

**Design** (one per company, JSON in `CompanyProfiles.PrintDesign`; null = Classic). `GET / PUT api/print/design`
returns it with the ready designs as they ship.
- **Ready designs**: Classic (logo beside the name, rule under the letterhead, full grid), Modern (letterhead on a colour
  band, round corners, striped rows), Minimal (centred, serif, rows only). Picking one replaces the colour, fonts and
  letterhead layout after a confirm; **Reset to default** goes back to the chosen design as it ships. Nothing is saved
  until Save.
- **Colour and shape**: one main colour (8 swatches or a hex code) for the name, table header and lines; corners
  square / small / round; box borders none / thin / thick; table full grid / rows only / striped.
- **Text**: font Sans / Serif / Narrow; text size small / normal / large; company name size and Urdu name size (px).
- **Letterhead**: laid out by the ready design, or **placed by hand** in the letterhead designer: logo, company name,
  Urdu name, tagline, address, phone / email / website, NTN / STRN, branch line, free text, a line, a QR (website,
  phone or any text). Items sit in mm on the A4 printable width (190 mm) and are scaled down for A5 and other margins.
  Drag (0.5 mm snap), resize, arrow keys, Ctrl + click or a drawn box for several, duplicate, delete, undo / redo
  (the label designer's history and selection helpers). Height 15-70 mm; rule under the letterhead on or off.
- **Receipt rolls**: text size, name size, Urdu size and logo height (0 = no logo). Rolls always keep their compact,
  black, centred letterhead; the preset colours and table styles apply to A4 / A5 only.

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

The settings page now has four tabs: Company details (with bank details), Design, Sales invoices, Vouchers. Under
Company details and Design the preview switches between invoice, voucher and blank letterhead. Print settings moved into
Administration → Company setup with Branches and Series setup (the list had grown past six items).

## 7. Tests
- `PrintLayoutTests`: invoice content and escaping, copies, thermal layout, settings validation, and a real PDF from
  Chrome for A4 and 80 mm that must start with `%PDF` and embed Noto Nastaliq Urdu.
- `PrintSettingsTests`: save and read back, two companies never see each other's settings, validation errors (400),
  Viewer gets 403, preview HTML and preview PDF.
- `PrintDesignTests`: ready designs pass their own checks and round-trip, bad designs refused, colour / preset / table in
  the page, custom letterhead positions and A5 scaling, watermark once per page and never on rolls, margins, page
  numbers, QR, stamp, bank box and body switches, blank letterhead.
- `PrintSettingsTests.Design`: Classic until saved, a ready design adjusted and saved per company, bad values 400,
  layout switches kept, Viewer 403; preview with an unsaved design and a blank letterhead.
- Frontend: `rollRule` spec (thermal `@page` size).

## 8. Later
- Choose bank details from the cash & bank accounts instead of typing them.
- A designed footer zone (like the letterhead) if companies ask for it.
- More documents on the same engine: purchase, returns, delivery challan, cash / bank book, reports.
- Test thermal browser print on a real 80 mm printer.

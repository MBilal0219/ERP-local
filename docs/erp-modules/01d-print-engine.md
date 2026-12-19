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

## 7. Tests
- `PrintLayoutTests`: invoice content and escaping, copies, thermal layout, settings validation, and a real PDF from
  Chrome for A4 and 80 mm that must start with `%PDF` and embed Noto Nastaliq Urdu.
- `PrintSettingsTests`: save and read back, two companies never see each other's settings, validation errors (400),
  Viewer gets 403, preview HTML and preview PDF.
- Frontend: `rollRule` spec (thermal `@page` size).

## 8. Later
- **Print designer** (approved idea, not built): drag-drop letterhead, blank letterhead PDF, watermark (logo or text),
  theme colour / radius / border / table style, fonts and Urdu size, bank details, QR, page X of Y, margins, 3-4 ready
  designs with Reset. The body keeps flowing automatically.
- More documents on the same engine: purchase, returns, delivery challan, cash / bank book, reports.
- Test thermal browser print on a real 80 mm printer.

import { inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom, Observable } from 'rxjs';
import { quietErrors } from '../http/error-toast.interceptor';

export type PaperSize = 'A4' | 'A5' | 'B5' | 'Thermal80' | 'Thermal58';
export type PrintDocumentKind = 'Voucher' | 'SaleInvoice' | 'PartyLedger';

/** A document drawn by the print engine (module 01d): its HTML and the paper it is laid out for. */
export interface PrintedDocument {
  html: string;
  paper: PaperSize;
  fileName: string;
}

/** A template the document can print with (its report's active ones); the default prints on a plain click. */
export interface PrintChoice {
  id: string;
  name: string;
  paper: PaperSize;
  isDefault: boolean;
}

/** A value the report asks for each time it prints ("Gate pass no."). */
export interface PrintPrompt {
  key: string;
  label: string;
}

export interface PrintOptions {
  reportId: string;
  reportName: string;
  templates: PrintChoice[];
  prompts: PrintPrompt[];
}

/** What to print: a voucher or a sale by its id, or an account's ledger over a period. */
export type PrintTarget =
  | { doc: 'vouchers' | 'sales'; id: string }
  | { doc: 'ledger'; accountId: string; from: string; to: string };

/** Which template (null = the default) and the values asked when printing. */
export interface PrintChoices {
  templateId: string | null;
  values: Record<string, string | null>;
}

const BASE = '/api/print';

const ROLL_WIDTH_MM: Partial<Record<PaperSize, number>> = { Thermal80: 80, Thermal58: 58 };

/** px → mm at the CSS 96 dpi. */
const toMm = (px: number) => (px * 25.4) / 96;

/**
 * Prints and downloads documents through the print engine. The print window is opened while the click is still the
 * user's action (one opened after the data call is blocked as a pop-up), then filled with the server's HTML. A thermal
 * roll's page is made as long as its content before printing.
 */
/** The preview window's own buttons; hidden on paper. */
const PREVIEW_BAR = `<style>@media print{#eas-print-bar{display:none!important}}#eas-print-bar{position:sticky;top:0;z-index:10;display:flex;gap:8px;justify-content:flex-end;
padding:8px 12px;background:#fff;border-bottom:1px solid #e5e7eb;font:14px system-ui,sans-serif}#eas-print-bar button{padding:6px 14px;border-radius:8px;
border:1px solid #d1d5db;background:#fff;cursor:pointer}#eas-print-bar button.primary{background:var(--eas-primary);border-color:var(--eas-primary);color:#fff}</style>
<div id="eas-print-bar"><button type="button" id="eas-print-close">Close</button><button type="button" class="primary" id="eas-print-again">Print</button></div>`;

@Injectable({ providedIn: 'root' })
export class PrintService {
  private readonly http = inject(HttpClient);

  /** The templates the document's report offers, and what it asks when printing (quiet: printing works without them). */
  options(doc: PrintTarget['doc']): Observable<PrintOptions> {
    return this.http.get<PrintOptions>(`${BASE}/${doc}/options`, quietErrors());
  }

  document(t: PrintTarget, c: PrintChoices): Observable<PrintedDocument> {
    const [url, body] = request(t, c);
    return this.http.post<PrintedDocument>(url, body);
  }

  pdf(t: PrintTarget, c: PrintChoices): Observable<Blob> {
    const [url, body] = request(t, c);
    return this.http.post(`${url}/pdf`, body, { responseType: 'blob' });
  }

  /** Opens the print window now; call {@link fill} with the document when it arrives. Null = the browser blocked it. */
  open(): Window | null {
    const win = window.open('', '_blank', 'width=1024,height=768');
    win?.document.write('<p style="font:14px system-ui,sans-serif;padding:20px;color:#0f4c4c">Preparing the print…</p>');
    return win;
  }

  /**
   * Writes the document, waits for its fonts and pictures, sizes a thermal roll, then prints. The window stays open
   * (Cancel in the print dialog leaves the preview showing), with Print / Close buttons that do not print.
   */
  async fill(win: Window, doc: PrintedDocument): Promise<void> {
    win.document.open();
    win.document.write(doc.html);
    win.document.close();
    await settle(win);
    const width = ROLL_WIDTH_MM[doc.paper];
    if (width) {
      const papers = Array.from(win.document.querySelectorAll<HTMLElement>('.paper'));
      const height = Math.max(1, ...papers.map((c) => c.getBoundingClientRect().height));
      const style = win.document.createElement('style');
      style.textContent = rollRule(width, toMm(height));
      win.document.head.appendChild(style);
    }
    win.document.body.insertAdjacentHTML('afterbegin', PREVIEW_BAR);
    // The app's theme colour (the window has none of the app's styles).
    win.document.body.style.setProperty('--eas-primary', getComputedStyle(document.documentElement).getPropertyValue('--primary').trim() || 'black');
    win.document.getElementById('eas-print-again')?.addEventListener('click', () => win.print());
    win.document.getElementById('eas-print-close')?.addEventListener('click', () => win.close());
    win.focus();
    win.print();
  }

  /** Print in one step: open, fetch, fill. Errors close the window and are thrown to the caller. */
  async print(t: PrintTarget, c: PrintChoices): Promise<'printed' | 'blocked'> {
    const win = this.open();
    if (!win) return 'blocked';
    try {
      await this.fill(win, await firstValueFrom(this.document(t, c)));
      return 'printed';
    } catch (error) {
      win.close();
      throw error;
    }
  }

  /** Saves the PDF the server draws. */
  async download(t: PrintTarget, c: PrintChoices, fileName: string): Promise<void> {
    saveBlob(await firstValueFrom(this.pdf(t, c)), fileName.endsWith('.pdf') ? fileName : `${fileName}.pdf`);
  }
}

function request(t: PrintTarget, c: PrintChoices): [string, object] {
  const choice = { templateId: c.templateId, values: c.values };
  return t.doc === 'ledger'
    ? [`${BASE}/ledger`, { accountId: t.accountId, from: t.from, to: t.to, ...choice }]
    : [`${BASE}/${t.doc}/${t.id}`, choice];
}

/** The @page rule for a roll: its width, as long as the content (plus a little to tear off). */
export function rollRule(widthMm: number, heightMm: number): string {
  return `@page { size: ${widthMm}mm ${Math.ceil(heightMm) + 4}mm; margin: 0; }`;
}

export function saveBlob(blob: Blob, fileName: string): void {
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = fileName;
  a.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

/** Fonts (the Urdu one) and pictures (the logo) loaded, or 5 s, whichever comes first. */
async function settle(win: Window): Promise<void> {
  const images = Array.from(win.document.images).map((img) =>
    img.complete ? Promise.resolve() : new Promise<void>((done) => { img.onload = img.onerror = () => done(); }));
  void win.document.body?.offsetHeight;   // lay out now, so the fonts it uses are asked for
  const fonts = win.document.fonts;
  const urdu = fonts && win.document.querySelector('.ur') ? fonts.load('20px "Noto Nastaliq Urdu"').then(() => undefined) : Promise.resolve();
  const ready = Promise.all([urdu, fonts?.ready ?? Promise.resolve(), ...images]);
  await Promise.race([ready, new Promise((done) => setTimeout(done, 5000))]);
}

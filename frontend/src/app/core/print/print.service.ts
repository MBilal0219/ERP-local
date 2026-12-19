import { inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom, Observable } from 'rxjs';

export type PaperSize = 'A4' | 'A5' | 'Thermal80' | 'Thermal58';
export type PrintDocumentKind = 'Voucher' | 'SaleInvoice';

/** A document drawn by the print engine (module 01d): its HTML and the paper it is laid out for. */
export interface PrintedDocument {
  html: string;
  paper: PaperSize;
  fileName: string;
}

/** The documents the engine prints, by their API path. */
export type PrintTarget = { doc: 'vouchers' | 'sales'; id: string };

const BASE = '/api/print';

const ROLL_WIDTH_MM: Partial<Record<PaperSize, number>> = { Thermal80: 80, Thermal58: 58 };

/** px → mm at the CSS 96 dpi. */
const toMm = (px: number) => (px * 25.4) / 96;

/**
 * Prints and downloads documents through the print engine. The print window is opened while the click is still the
 * user's action (one opened after the data call is blocked as a pop-up), then filled with the server's HTML. A thermal
 * roll's page is made as long as its content before printing.
 */
@Injectable({ providedIn: 'root' })
export class PrintService {
  private readonly http = inject(HttpClient);

  document(t: PrintTarget): Observable<PrintedDocument> {
    return this.http.get<PrintedDocument>(`${BASE}/${t.doc}/${t.id}`);
  }

  pdf(t: PrintTarget): Observable<Blob> {
    return this.http.get(`${BASE}/${t.doc}/${t.id}/pdf`, { responseType: 'blob' });
  }

  /** Opens the print window now; call {@link fill} with the document when it arrives. Null = the browser blocked it. */
  open(): Window | null {
    const win = window.open('', '_blank', 'width=1024,height=768');
    win?.document.write('<p style="font:14px system-ui,sans-serif;padding:20px;color:#0f4c4c">Preparing the print…</p>');
    return win;
  }

  /** Writes the document, waits for its fonts and pictures, sizes a thermal roll, then prints and closes the window. */
  async fill(win: Window, doc: PrintedDocument): Promise<void> {
    win.document.open();
    win.document.write(doc.html);
    win.document.close();
    await settle(win);
    const width = ROLL_WIDTH_MM[doc.paper];
    if (width) {
      const copies = Array.from(win.document.querySelectorAll<HTMLElement>('.copy'));
      const height = Math.max(1, ...copies.map((c) => c.getBoundingClientRect().height));
      const rule = win.document.getElementById('page-size');
      if (rule) rule.textContent = rollRule(width, toMm(height));
    }
    win.addEventListener('afterprint', () => win.close());
    win.focus();
    win.print();
  }

  /** Print in one step: open, fetch, fill. Errors close the window and are thrown to the caller. */
  async print(t: PrintTarget): Promise<'printed' | 'blocked'> {
    const win = this.open();
    if (!win) return 'blocked';
    try {
      await this.fill(win, await firstValueFrom(this.document(t)));
      return 'printed';
    } catch (error) {
      win.close();
      throw error;
    }
  }

  /** Saves the PDF the server draws. */
  async download(t: PrintTarget, fileName: string): Promise<void> {
    saveBlob(await firstValueFrom(this.pdf(t)), fileName.endsWith('.pdf') ? fileName : `${fileName}.pdf`);
  }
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

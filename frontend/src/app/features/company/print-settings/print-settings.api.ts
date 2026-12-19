import { inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { PaperSize, PrintDocumentKind, PrintedDocument } from '../../../core/print/print.service';

/** The company's letterhead on every printed document. `companyName` is the company's own name (used when printName is empty). */
export interface Letterhead {
  companyName: string;
  printName: string | null;
  nameUr: string | null;
  tagline: string | null;
  address: string | null;
  phone: string | null;
  email: string | null;
  website: string | null;
  ntn: string | null;
  strn: string | null;
  hasLogo: boolean;
}

export type LetterheadDraft = Omit<Letterhead, 'companyName' | 'hasLogo'>;

/** How one document prints. `saved` false = nothing saved yet; the values are its defaults. */
export interface PrintSetting {
  kind: PrintDocumentKind;
  defaultTitle: string;
  paper: PaperSize;
  title: string | null;
  showLogo: boolean;
  showUrdu: boolean;
  terms: string | null;
  footer: string | null;
  signatures: string[];
  copies: number;
  saved: boolean;
}

export type PrintSettingDraft = Pick<PrintSetting, 'paper' | 'title' | 'showLogo' | 'showUrdu' | 'terms' | 'footer' | 'signatures' | 'copies'>;

export const PAPERS: { value: PaperSize; label: string; hint: string }[] = [
  { value: 'A4', label: 'A4', hint: 'Office printers' },
  { value: 'A5', label: 'A5', hint: 'Half an A4 sheet' },
  { value: 'Thermal80', label: '80 mm roll', hint: 'Counter receipt printers' },
  { value: 'Thermal58', label: '58 mm roll', hint: 'Small receipt printers' },
];

export const DOCUMENT_LABELS: Record<PrintDocumentKind, string> = { Voucher: 'Vouchers', SaleInvoice: 'Sales invoices' };

export const MAX_SIGNATURES = 4;

export function letterheadDraft(l: Letterhead): LetterheadDraft {
  const { companyName: _name, hasLogo: _logo, ...draft } = l;
  return draft;
}

export function settingDraft(s: PrintSetting): PrintSettingDraft {
  return { paper: s.paper, title: s.title, showLogo: s.showLogo, showUrdu: s.showUrdu, terms: s.terms, footer: s.footer, signatures: [...s.signatures], copies: s.copies };
}

const BASE = '/api/print';

@Injectable({ providedIn: 'root' })
export class PrintSettingsApi {
  private readonly http = inject(HttpClient);

  letterhead(): Observable<Letterhead> {
    return this.http.get<Letterhead>(`${BASE}/letterhead`);
  }

  saveLetterhead(body: LetterheadDraft): Observable<Letterhead> {
    return this.http.put<Letterhead>(`${BASE}/letterhead`, body);
  }

  settings(): Observable<PrintSetting[]> {
    return this.http.get<PrintSetting[]>(`${BASE}/settings`);
  }

  saveSetting(kind: PrintDocumentKind, body: PrintSettingDraft): Observable<PrintSetting> {
    return this.http.put<PrintSetting>(`${BASE}/settings/${kind}`, body);
  }

  preview(kind: PrintDocumentKind, settings: PrintSettingDraft, letterhead: LetterheadDraft | null): Observable<PrintedDocument> {
    return this.http.post<PrintedDocument>(`${BASE}/preview`, { kind, settings, letterhead });
  }

  previewPdf(kind: PrintDocumentKind, settings: PrintSettingDraft, letterhead: LetterheadDraft | null): Observable<Blob> {
    return this.http.post(`${BASE}/preview/pdf`, { kind, settings, letterhead }, { responseType: 'blob' });
  }
}

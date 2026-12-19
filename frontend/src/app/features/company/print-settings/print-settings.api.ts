import { inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { PaperSize, PrintDocumentKind, PrintedDocument } from '../../../core/print/print.service';
import {
  CanvasDocType, CanvasMeta, CanvasPage, CanvasTemplate, PageFormat, PageOrientation, RenderMode, SampleVariant,
} from './template-designer/canvas.model';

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
  bankDetails: string | null;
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
  layout: DocumentLayout;
  /** Its default print template (used once documents print from templates); null = none yet. */
  templateId: string | null;
}

export type PrintSettingDraft = Pick<
  PrintSetting, 'paper' | 'title' | 'showLogo' | 'showUrdu' | 'terms' | 'footer' | 'signatures' | 'copies' | 'layout' | 'templateId'
>;

// ---- Templates (drawn freely in the document designer) ----

export interface PrintTemplateListItem {
  id: string;
  name: string;
  doc: CanvasDocType;
  format: PageFormat;
  starter: string;
  updatedAt: string;
  usedBy: PrintDocumentKind[];
}

export interface PrintTemplate {
  id: string;
  name: string;
  design: CanvasTemplate;
  updatedAt: string;
  usedBy: PrintDocumentKind[];
}

/** A new template: a ready design on a page, or a copy of another. */
export interface CreateTemplate {
  name: string;
  starter?: string;
  format?: PageFormat;
  orientation?: PageOrientation;
  width?: number | null;
  height?: number | null;
  doc?: CanvasDocType | null;
  copyOf?: string;
}

export interface RenderRequest {
  design: CanvasTemplate;
  variant: SampleVariant;
  seed: number;
  mode: RenderMode;
}

export type MarginSize = 'Small' | 'Normal' | 'Large';
export type WatermarkKind = 'None' | 'Logo' | 'Text';

export interface WatermarkSetting {
  kind: WatermarkKind;
  text: string | null;
  /** 2–40 % */
  opacity: number;
  /** 10–100 % of the page width */
  size: number;
  /** -90–90 degrees */
  angle: number;
}

/** A document's own layout switches on top of the design. */
export interface DocumentLayout {
  margins: MarginSize;
  amountInWords: boolean;
  showSku: boolean;
  previousBalance: boolean;
  bankDetails: boolean;
  stampBox: boolean;
  qr: boolean;
  pageNumbers: boolean;
  watermark: WatermarkSetting;
}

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
  return {
    paper: s.paper, title: s.title, showLogo: s.showLogo, showUrdu: s.showUrdu, terms: s.terms, footer: s.footer, signatures: [...s.signatures], copies: s.copies,
    layout: structuredClone(s.layout), templateId: s.templateId ?? null,
  };
}

/** What the preview asks for: unsaved values (null = the saved ones), and blank = the letterhead alone. */
export interface PreviewRequest {
  kind: PrintDocumentKind;
  settings: PrintSettingDraft;
  letterhead: LetterheadDraft | null;
  blank: boolean;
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

  templates(): Observable<PrintTemplateListItem[]> {
    return this.http.get<PrintTemplateListItem[]>(`${BASE}/templates`);
  }

  /** The ready designs and, per kind of document, its placeholders and lists. */
  meta(): Observable<CanvasMeta> {
    return this.http.get<CanvasMeta>(`${BASE}/templates/meta`);
  }

  /** A ready design on a page (Reset). */
  starter(key: string, page: Pick<CanvasPage, 'format' | 'orientation' | 'width' | 'height'>, doc: CanvasDocType): Observable<CanvasTemplate> {
    const params: Record<string, string> = { format: page.format, orientation: page.orientation, doc };
    if (page.format === 'Custom') Object.assign(params, { width: String(page.width), height: String(page.height) });
    return this.http.get<CanvasTemplate>(`${BASE}/templates/starters/${encodeURIComponent(key)}`, { params });
  }

  /** An unsaved design on sample data: the page to edit on, or the document as it prints. */
  render(body: RenderRequest): Observable<{ html: string }> {
    return this.http.post<{ html: string }>(`${BASE}/templates/render`, body);
  }

  renderPdf(body: RenderRequest): Observable<Blob> {
    return this.http.post(`${BASE}/templates/render/pdf`, body, { responseType: 'blob' });
  }

  template(id: string): Observable<PrintTemplate> {
    return this.http.get<PrintTemplate>(`${BASE}/templates/${id}`);
  }

  createTemplate(body: CreateTemplate): Observable<PrintTemplate> {
    return this.http.post<PrintTemplate>(`${BASE}/templates`, body);
  }

  saveTemplate(id: string, body: { name: string; design: CanvasTemplate }): Observable<PrintTemplate> {
    return this.http.put<PrintTemplate>(`${BASE}/templates/${id}`, body);
  }

  deleteTemplate(id: string): Observable<void> {
    return this.http.delete<void>(`${BASE}/templates/${id}`);
  }

  settings(): Observable<PrintSetting[]> {
    return this.http.get<PrintSetting[]>(`${BASE}/settings`);
  }

  saveSetting(kind: PrintDocumentKind, body: PrintSettingDraft): Observable<PrintSetting> {
    return this.http.put<PrintSetting>(`${BASE}/settings/${kind}`, body);
  }

  preview(body: PreviewRequest): Observable<PrintedDocument> {
    return this.http.post<PrintedDocument>(`${BASE}/preview`, body);
  }

  previewPdf(body: PreviewRequest): Observable<Blob> {
    return this.http.post(`${BASE}/preview/pdf`, body, { responseType: 'blob' });
  }
}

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
  /** The print template it uses; null = the built-in Classic design. */
  templateId: string | null;
}

export type PrintSettingDraft = Pick<
  PrintSetting, 'paper' | 'title' | 'showLogo' | 'showUrdu' | 'terms' | 'footer' | 'signatures' | 'copies' | 'layout' | 'templateId'
>;

// ---- Templates (theme, fonts, letterhead layout, body blocks, thermal sizes) ----

export type DesignPreset = 'Blank' | 'Classic' | 'Modern' | 'Minimal';
export type DesignRadius = 'None' | 'Small' | 'Round';
export type DesignBorder = 'None' | 'Thin' | 'Thick';
export type TableStyle = 'Grid' | 'Rows' | 'Zebra';
export type DesignFont = 'Sans' | 'Serif' | 'Narrow';
export type TextSize = 'Small' | 'Normal' | 'Large';
export type HeaderMode = 'Auto' | 'Custom';
export type HeaderElementKind = 'Logo' | 'Name' | 'NameUr' | 'Tagline' | 'Address' | 'Contact' | 'Tax' | 'Branch' | 'Text' | 'Line' | 'Qr';
export type ElementAlign = 'Left' | 'Center' | 'Right';

/** One thing on a custom letterhead, in mm on the A4 canvas (190 mm wide). `size` is the font size in px. */
export interface HeaderElement {
  id: string;
  kind: HeaderElementKind;
  x: number;
  y: number;
  w: number;
  h: number;
  size: number;
  align: ElementAlign;
  bold: boolean;
  accent: boolean;
  text: string | null;
}

export interface ThermalDesign {
  fontSize: number;
  nameSize: number;
  urduSize: number;
  logoMm: number;
}

/** One part of the page body as the designer left it: hidden, text size (% of normal), place in the order. */
export interface BlockStyle {
  key: BlockKey;
  hidden: boolean;
  scale: number;
  order: number;
}

/** The parts of the page body, in their default order. */
export const BLOCK_KEYS = ['head', 'facts', 'parties', 'note', 'lines', 'summary', 'words', 'entered', 'bank', 'terms', 'end', 'foot'] as const;
export type BlockKey = (typeof BLOCK_KEYS)[number];
/** Always printed: the title and number, the table and the totals. */
export const FIXED_BLOCKS: BlockKey[] = ['head', 'lines', 'summary'];
export const BLOCK_LABELS: Record<BlockKey, string> = {
  head: 'Title and number', facts: 'Details', parties: 'Bill to', note: 'Narration / notes', lines: 'Item table', summary: 'Totals',
  words: 'Amount in words', entered: 'Entered by', bank: 'Bank details', terms: 'Terms', end: 'Signatures', foot: 'Footer',
};
export const defaultOrder = (key: BlockKey) => BLOCK_KEYS.indexOf(key) * 2;

export interface PrintDesign {
  preset: DesignPreset;
  color: string;
  radius: DesignRadius;
  border: DesignBorder;
  table: TableStyle;
  font: DesignFont;
  fontSize: TextSize;
  nameSize: number;
  urduSize: number;
  headerLine: boolean;
  header: HeaderMode;
  headerHeight: number;
  elements: HeaderElement[];
  thermal: ThermalDesign;
  blocks: BlockStyle[] | null;
}

export interface PrintTemplateListItem {
  id: string;
  name: string;
  preset: DesignPreset;
  color: string;
  updatedAt: string;
  usedBy: PrintDocumentKind[];
}

export interface PrintTemplate {
  id: string;
  name: string;
  design: PrintDesign;
  updatedAt: string;
  usedBy: PrintDocumentKind[];
}

export interface PrintPreset {
  preset: DesignPreset;
  design: PrintDesign;
}

/** A new template: from a ready design (Blank = an empty page) or a copy of another. */
export interface CreateTemplate {
  name: string;
  preset?: DesignPreset;
  copyOf?: string;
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

/** The letterhead designer's canvas: an A4 sheet's printable width at normal margins. */
export const CANVAS_WIDTH = 190;

export const PRESET_INFO: Record<DesignPreset, string> = {
  Blank: 'An empty letterhead: place the logo, name and lines yourself.',
  Classic: 'Logo beside the name, a rule under the letterhead, a full grid.',
  Modern: 'The letterhead on a colour band, round corners, striped rows.',
  Minimal: 'Centred and quiet, a serif font, rows only.',
};

export const ELEMENT_LABELS: Record<HeaderElementKind, string> = {
  Logo: 'Logo', Name: 'Company name', NameUr: 'Urdu name', Tagline: 'Tagline', Address: 'Address', Contact: 'Phone · email · website',
  Tax: 'NTN · STRN', Branch: 'Branch line', Text: 'Text', Line: 'Line', Qr: 'QR code',
};

export const COLOR_SWATCHES = ['#0F4C4C', '#1E3A8A', '#1F2937', '#7A1F1F', '#14532D', '#7C2D12', '#4C1D95', '#B45309'];

export function designDraft(d: PrintDesign): PrintDesign {
  return structuredClone(d);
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

/** What the preview asks for: unsaved values (null = the saved ones; design null = the settings' template), and blank = the letterhead alone. */
export interface PreviewRequest {
  kind: PrintDocumentKind;
  settings: PrintSettingDraft;
  letterhead: LetterheadDraft | null;
  design: PrintDesign | null;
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

  presets(): Observable<PrintPreset[]> {
    return this.http.get<PrintPreset[]>(`${BASE}/templates/presets`);
  }

  template(id: string): Observable<PrintTemplate> {
    return this.http.get<PrintTemplate>(`${BASE}/templates/${id}`);
  }

  createTemplate(body: CreateTemplate): Observable<PrintTemplate> {
    return this.http.post<PrintTemplate>(`${BASE}/templates`, body);
  }

  saveTemplate(id: string, body: { name: string; design: PrintDesign }): Observable<PrintTemplate> {
    return this.http.put<PrintTemplate>(`${BASE}/templates/${id}`, body);
  }

  deleteTemplate(id: string): Observable<void> {
    return this.http.delete<void>(`${BASE}/templates/${id}`);
  }

  /** The company logo (uploaded in Barcode settings), to show on the letterhead designer. */
  logo(): Observable<{ dataUrl: string } | null> {
    return this.http.get<{ dataUrl: string } | null>('/api/company/logo');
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

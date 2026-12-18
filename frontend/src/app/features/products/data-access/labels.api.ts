import { inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { BarcodeSymbology } from './barcodes.api';

/** What a label prints (names as the API sends them). */
export type LabelTarget = 'Variant' | 'Batch' | 'Store' | 'Party' | 'Employee' | 'Asset' | 'Custom';
export type LabelLayout = 'Roll' | 'Sheet';
export type LabelElementKind = 'Code' | 'Field' | 'Text' | 'Logo' | 'Line' | 'Box';
export type QrContent = 'Code' | 'Link' | 'Fields' | 'VCard';
export type LabelAlign = 'Start' | 'Center' | 'End';

export const LABEL_TARGETS: { value: LabelTarget; label: string }[] = [
  { value: 'Variant', label: 'Items' },
  { value: 'Batch', label: 'Batches' },
  { value: 'Store', label: 'Store racks' },
  { value: 'Party', label: 'Customers & suppliers' },
  { value: 'Employee', label: 'Employees' },
  { value: 'Asset', label: 'Assets' },
  { value: 'Custom', label: 'Free text' },
];

export function targetLabel(value: LabelTarget): string {
  return LABEL_TARGETS.find((t) => t.value === value)?.label ?? value;
}

/** The fields a Field element can show; "attr:<name>" adds a colour, size or other attribute. */
export const LABEL_FIELDS: { value: string; label: string }[] = [
  { value: 'name', label: 'Name' },
  { value: 'nameUr', label: 'Urdu name' },
  { value: 'sku', label: 'SKU' },
  { value: 'code', label: 'Code (as text)' },
  { value: 'variant', label: 'Colour / size' },
  { value: 'unit', label: 'Unit' },
  { value: 'pack', label: 'Pack (what it holds)' },
  { value: 'qty', label: 'Quantity' },
  { value: 'price', label: 'Retail price' },
  { value: 'wholesale', label: 'Wholesale price' },
  { value: 'dealer', label: 'Dealer price' },
  { value: 'batch', label: 'Batch no' },
  { value: 'date', label: 'Date' },
  { value: 'store', label: 'Store' },
  { value: 'company', label: 'Company name' },
  { value: 'branchPhone', label: 'Branch phone' },
];

export function fieldLabel(key: string | null | undefined): string {
  if (!key) return 'Field';
  if (key.startsWith('attr:')) return key.slice(5);
  return LABEL_FIELDS.find((f) => f.value === key)?.label ?? key;
}

export interface LabelSheet {
  layout: LabelLayout;
  pageWidthMm: number;
  pageHeightMm: number;
  columns: number;
  rows: number;
  gapXMm: number;
  gapYMm: number;
  marginTopMm: number;
  marginLeftMm: number;
}

export interface LabelElement {
  id: string;
  kind: LabelElementKind;
  x: number;
  y: number;
  w: number;
  h: number;
  symbology?: BarcodeSymbology | null;
  content?: QrContent | null;
  template?: string | null;
  logo?: boolean;
  showText?: boolean;
  field?: string | null;
  text?: string | null;
  fontPt?: number;
  bold?: boolean;
  align?: LabelAlign;
  maxLines?: number;
  shrink?: boolean;
  strokeMm?: number;
}

export interface LabelDesign {
  sheet: LabelSheet;
  elements: LabelElement[];
  /** Black-only printer: the logo prints black and white. */
  thermal: boolean;
}

export interface LabelTemplate {
  id: string;
  name: string;
  targetType: LabelTarget;
  widthMm: number;
  heightMm: number;
  design: LabelDesign;
  starterKey: string | null;
  isDefault: boolean;
  isActive: boolean;
  createdAt: string;
  updatedAt: string | null;
  /** The printer a print with this template starts with; null = the branch's default. */
  printerProfileId: string | null;
  /** Printed with at least once: kept for the print log (switch it off instead of deleting). */
  printed: boolean;
}

export interface SaveLabelTemplate {
  name: string;
  targetType: LabelTarget;
  widthMm: number;
  heightMm: number;
  design: LabelDesign;
  isDefault: boolean;
  isActive: boolean;
  starterKey?: string | null;
  printerProfileId?: string | null;
}

export interface LabelStarter {
  key: string;
  name: string;
  description: string;
  targetType: LabelTarget;
  widthMm: number;
  heightMm: number;
  design: LabelDesign;
}

/** What one label prints: field values by key, and the code with its type. */
export interface LabelData {
  title: string;
  fields: Record<string, string | null>;
  code: string | null;
  symbology: BarcodeSymbology;
}

/** Module 06b step 2: label templates, the built-in starters and the preview data. */
// ---- Step 3: printers and printing ----

/** A4 sticker sheet, thermal label roll, or a receipt roll 58 / 80 mm wide. */
export type PrinterKind = 'Sheet' | 'LabelRoll' | 'Receipt58' | 'Receipt80';

export const PRINTER_KINDS: { value: PrinterKind; label: string }[] = [
  { value: 'LabelRoll', label: 'Label roll (thermal)' },
  { value: 'Sheet', label: 'A4 sticker sheet' },
  { value: 'Receipt80', label: 'Receipt roll 80 mm' },
  { value: 'Receipt58', label: 'Receipt roll 58 mm' },
];

export const PRINTER_DPIS = [203, 300, 600] as const;

export function printerKindLabel(kind: PrinterKind): string {
  return PRINTER_KINDS.find((k) => k.value === kind)?.label ?? kind;
}

export interface PrinterProfile {
  id: string;
  name: string;
  /** Null = every branch. */
  branchId: string | null;
  branchName: string | null;
  kind: PrinterKind;
  dpi: number;
  offsetXMm: number;
  offsetYMm: number;
  isDefault: boolean;
  isActive: boolean;
  remarks: string | null;
}

export interface SavePrinterProfile {
  name: string;
  branchId: string | null;
  kind: PrinterKind;
  dpi: number;
  offsetXMm: number;
  offsetYMm: number;
  isDefault: boolean;
  isActive: boolean;
  remarks: string | null;
}

export type PrintSource = 'screen' | 'product' | 'purchase' | 'stock' | 'batch' | 'quick';

/** One line of a print: an item (and pack, batch) and how many labels. */
export interface PrintRow {
  variantId: string;
  productUnitId: string | null;
  batchId: string | null;
  copies: number;
}

export interface PrintRows {
  source: PrintSource;
  sourceId: string | null;
  sourceLabel: string | null;
  rows: PrintRow[];
}

export interface PrintLogEntry {
  id: string;
  templateId: string;
  templateName: string;
  printerProfileId: string | null;
  printerName: string | null;
  source: PrintSource;
  sourceId: string | null;
  labels: number;
  items: number;
  summary: string | null;
  createdAt: string;
  printedBy: string | null;
}

export interface LogPrint {
  templateId: string;
  printerProfileId: string | null;
  source: PrintSource;
  sourceId: string | null;
  labels: number;
  items: number;
  summary: string | null;
}

@Injectable({ providedIn: 'root' })
export class LabelsApi {
  private readonly http = inject(HttpClient);

  templates(): Observable<LabelTemplate[]> {
    return this.http.get<LabelTemplate[]>('/api/labels/templates');
  }

  template(id: string): Observable<LabelTemplate> {
    return this.http.get<LabelTemplate>(`/api/labels/templates/${id}`);
  }

  create(body: SaveLabelTemplate): Observable<LabelTemplate> {
    return this.http.post<LabelTemplate>('/api/labels/templates', body);
  }

  update(id: string, body: SaveLabelTemplate): Observable<LabelTemplate> {
    return this.http.put<LabelTemplate>(`/api/labels/templates/${id}`, body);
  }

  duplicate(id: string): Observable<LabelTemplate> {
    return this.http.post<LabelTemplate>(`/api/labels/templates/${id}/duplicate`, {});
  }

  remove(id: string): Observable<void> {
    return this.http.delete<void>(`/api/labels/templates/${id}`);
  }

  starters(): Observable<LabelStarter[]> {
    return this.http.get<LabelStarter[]>('/api/labels/starters');
  }

  /** A label's values for an item (and pack); without one, any item with a code. Null when there are no products. */
  data(variantId?: string | null, productUnitId?: string | null): Observable<LabelData | null> {
    const params: Record<string, string> = {};
    if (variantId) params['variantId'] = variantId;
    if (productUnitId) params['productUnitId'] = productUnitId;
    return this.http.get<LabelData | null>('/api/labels/data', { params });
  }

  printers(): Observable<PrinterProfile[]> {
    return this.http.get<PrinterProfile[]>('/api/labels/printers');
  }

  createPrinter(body: SavePrinterProfile): Observable<PrinterProfile> {
    return this.http.post<PrinterProfile>('/api/labels/printers', body);
  }

  updatePrinter(id: string, body: SavePrinterProfile): Observable<PrinterProfile> {
    return this.http.put<PrinterProfile>(`/api/labels/printers/${id}`, body);
  }

  removePrinter(id: string): Observable<void> {
    return this.http.delete<void>(`/api/labels/printers/${id}`);
  }

  /** What a print button prints: a product's items, a purchase's or stock document's packs, or one batch. */
  printRows(source: Exclude<PrintSource, 'screen' | 'quick'>, id: string): Observable<PrintRows> {
    return this.http.get<PrintRows>('/api/labels/print/rows', { params: { source, id } });
  }

  /** Label data of many lines at once, in order. */
  printData(rows: PrintRow[]): Observable<LabelData[]> {
    return this.http.post<LabelData[]>('/api/labels/print/data', { rows });
  }

  logPrint(body: LogPrint): Observable<{ id: string }> {
    return this.http.post<{ id: string }>('/api/labels/print/log', body);
  }

  printLog(sourceId?: string | null, take = 20): Observable<PrintLogEntry[]> {
    const params: Record<string, string> = { take: String(take) };
    if (sourceId) params['sourceId'] = sourceId;
    return this.http.get<PrintLogEntry[]>('/api/labels/print/log', { params });
  }
}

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
}

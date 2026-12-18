import { inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { map, Observable } from 'rxjs';

/** Barcode types (names as the API sends them). */
export type BarcodeSymbology = 'Code128' | 'Ean13' | 'Ean8' | 'UpcA' | 'Itf14' | 'Gs1_128' | 'QrCode' | 'DataMatrix' | 'Code39';
export type BarcodeSource = 'Generated' | 'Supplier' | 'Manual';

export const SYMBOLOGIES: { value: BarcodeSymbology; label: string; hint: string }[] = [
  { value: 'Code128', label: 'Code 128', hint: 'Letters and digits; best for your own codes' },
  { value: 'Ean13', label: 'EAN-13', hint: '13 digits; retail, GS1 or in-store "2…"' },
  { value: 'Ean8', label: 'EAN-8', hint: '8 digits; small packs' },
  { value: 'UpcA', label: 'UPC-A', hint: '12 digits; North American retail' },
  { value: 'Itf14', label: 'ITF-14', hint: '14 digits; cartons' },
  { value: 'Gs1_128', label: 'GS1-128', hint: 'With (AI) fields: batch, expiry' },
  { value: 'QrCode', label: 'QR code', hint: 'Phones read it; can carry the logo' },
  { value: 'DataMatrix', label: 'Data Matrix', hint: 'Tiny parts and engraving' },
  { value: 'Code39', label: 'Code 39', hint: 'Older scanners; upper case only' },
];

export function symbologyLabel(value: BarcodeSymbology): string {
  return SYMBOLOGIES.find((s) => s.value === value)?.label ?? value;
}

export const SOURCE_LABELS: Record<BarcodeSource, string> = { Generated: 'Made here', Supplier: "Supplier's", Manual: 'Typed' };

/** A code of a product. Variant name null = the default variant; unit null = one base unit. */
export interface BarcodeItem {
  id: string;
  variantId: string;
  variantSku: string;
  variantName: string | null;
  productUnitId: string | null;
  unitCode: string | null;
  qty: number;
  code: string;
  symbology: BarcodeSymbology;
  source: BarcodeSource;
  isPrimary: boolean;
  isActive: boolean;
  createdAt: string;
}

/** What a scanned code is: the product, its variant, and for a pack code its unit and how many base units it holds. */
export interface BarcodeHit {
  code: string;
  productId: string;
  productName: string;
  variantId: string;
  sku: string;
  variantName: string | null;
  isDefault: boolean;
  productUnitId: string | null;
  unitCode: string | null;
  qty: number;
}

export interface AddBarcode {
  variantId: string;
  productUnitId: string | null;
  /** Empty = made by the company's number rule. */
  code: string | null;
  symbology: BarcodeSymbology | null;
  source: BarcodeSource;
}

export interface BarcodeSettings {
  itemSymbology: BarcodeSymbology;
  itemPattern: string;
  prefix: string | null;
  gs1Prefix: string | null;
  nextSeq: number;
  autoOnCreate: boolean;
  qrLogo: boolean;
  qrLogoPercent: number;
  /** The next code the rule makes (read only). */
  sample?: string | null;
  sampleError?: string | null;
}

export interface CompanyLogo {
  dataUrl: string;
  contentType: string;
  updatedAt: string;
}

/** Module 06b: codes on items, the number rule and the company logo for QR codes. */
@Injectable({ providedIn: 'root' })
export class BarcodesApi {
  private readonly http = inject(HttpClient);

  /** What a scanned or typed code is (a code, or a product / variant SKU); 404 when nothing has it. */
  lookup(code: string): Observable<BarcodeHit> {
    return this.http.get<BarcodeHit>('/api/barcodes/lookup', { params: { code } });
  }

  list(productId: string): Observable<BarcodeItem[]> {
    return this.http.get<BarcodeItem[]>(`/api/products/${productId}/barcodes`);
  }

  add(productId: string, body: AddBarcode): Observable<BarcodeItem> {
    return this.http.post<BarcodeItem>(`/api/products/${productId}/barcodes`, body);
  }

  update(id: string, isPrimary: boolean, isActive: boolean): Observable<BarcodeItem> {
    return this.http.put<BarcodeItem>(`/api/barcodes/${id}`, { isPrimary, isActive });
  }

  /** A code for every item without one (or one product's), by the number rule; returns how many were made. */
  generate(productId: string | null = null): Observable<number> {
    return this.http.post<{ made: number }>('/api/barcodes/generate', { productId }).pipe(map((r) => r.made));
  }

  settings(): Observable<BarcodeSettings> {
    return this.http.get<BarcodeSettings>('/api/barcodes/settings');
  }

  saveSettings(body: BarcodeSettings): Observable<BarcodeSettings> {
    return this.http.put<BarcodeSettings>('/api/barcodes/settings', body);
  }

  preview(body: BarcodeSettings): Observable<BarcodeSettings> {
    return this.http.post<BarcodeSettings>('/api/barcodes/settings/preview', body);
  }

  /** The company logo, or null when there is none. */
  logo(): Observable<CompanyLogo | null> {
    return this.http.get<CompanyLogo | null>('/api/company/logo');
  }

  uploadLogo(file: File): Observable<CompanyLogo> {
    const form = new FormData();
    form.append('file', file);
    return this.http.post<CompanyLogo>('/api/company/logo', form);
  }

  removeLogo(): Observable<void> {
    return this.http.delete<void>('/api/company/logo');
  }
}

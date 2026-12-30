import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';

/** One record found (GET /api/search). */
export interface SearchHit {
  id: string;
  /** The number (INV-2627-00004), or the name of a party or product. */
  title: string;
  type: string | null;
  subtitle: string | null;
  date: string | null;
  amount: number | null;
  status: string | null;
  /** App route that opens it. */
  link: string;
  /** The text was its full number, SKU or barcode. */
  exact: boolean;
}

export type SearchKind = 'sales' | 'returns' | 'purchases' | 'purchase-returns' | 'orders' | 'stock' | 'vouchers' | 'cheques' | 'parties' | 'products';

export interface SearchGroup {
  kind: SearchKind;
  label: string;
  /** All matches; hits holds the first few. */
  count: number;
  hits: SearchHit[];
}

export interface SearchResult {
  /** What was looked for (a scanned QR line becomes its bill number). */
  term: string;
  /** Open this straight away: the text is one record's full number. */
  exact: string | null;
  groups: SearchGroup[];
}

export const SEARCH_MIN = 2;

export type SearchStatus = 'Draft' | 'Posted' | 'Cancelled';
export type SearchDue = 'Unpaid' | 'Overdue';

/** Narrowing a search: any of these, with or without text. Dates and amounts fit documents only. */
export interface SearchFilters {
  kind?: SearchKind;
  from?: string;
  to?: string;
  status?: SearchStatus;
  due?: SearchDue;
  mine?: boolean;
  min?: number;
  max?: number;
}

export const hasFilters = (f: SearchFilters): boolean =>
  !!(f.from || f.to || f.status || f.due || f.mine || f.min !== undefined || f.max !== undefined);

/** Each kind: its name, icon, colour (a soft theme tint behind its icon) and what the party / details column holds. */
export const SEARCH_KINDS: Record<SearchKind, { label: string; icon: string; tone: string; party: string }> = {
  sales: { label: 'Sales', icon: 'lucideReceipt', tone: 'bg-success/12 text-success', party: 'Customer' },
  returns: { label: 'Sales returns', icon: 'lucideUndo2', tone: 'bg-warning/15 text-warning-text', party: 'Customer' },
  purchases: { label: 'Purchases', icon: 'lucideShoppingCart', tone: 'bg-info/12 text-info', party: 'Vendor' },
  'purchase-returns': { label: 'Purchase returns', icon: 'lucideUndo2', tone: 'bg-warning/15 text-warning-text', party: 'Vendor' },
  orders: { label: 'Purchase orders', icon: 'lucideClipboardList', tone: 'bg-info/12 text-info', party: 'Vendor' },
  stock: { label: 'Stock documents', icon: 'lucideBoxes', tone: 'bg-chart-3/15 text-chart-3', party: 'Notes' },
  vouchers: { label: 'Vouchers', icon: 'lucideBookOpen', tone: 'bg-chart-4/12 text-chart-4', party: 'Narration' },
  cheques: { label: 'Cheques', icon: 'lucideBanknote', tone: 'bg-chart-1/15 text-chart-1', party: 'Party' },
  parties: { label: 'Parties', icon: 'lucideUsers', tone: 'bg-primary/12 text-primary', party: 'Code · phone · city' },
  products: { label: 'Products', icon: 'lucidePackage', tone: 'bg-chart-5/15 text-chart-5', party: 'SKU' },
};

@Injectable({ providedIn: 'root' })
export class SearchApi {
  private readonly http = inject(HttpClient);

  search(q: string, take = 5, filters: SearchFilters = {}): Observable<SearchResult> {
    let params = new HttpParams().set('q', q).set('take', take);
    for (const [key, value] of Object.entries(filters)) {
      if (value !== undefined && value !== null && value !== '' && value !== false) params = params.set(key, String(value));
    }
    return this.http.get<SearchResult>('/api/search', { params });
  }
}

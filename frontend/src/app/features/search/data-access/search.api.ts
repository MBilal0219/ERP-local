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

export type SearchKind = 'sales' | 'purchases' | 'orders' | 'stock' | 'vouchers' | 'cheques' | 'parties' | 'products';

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

@Injectable({ providedIn: 'root' })
export class SearchApi {
  private readonly http = inject(HttpClient);

  search(q: string, take = 5, kind?: SearchKind): Observable<SearchResult> {
    let params = new HttpParams().set('q', q).set('take', take);
    if (kind) params = params.set('kind', kind);
    return this.http.get<SearchResult>('/api/search', { params });
  }
}

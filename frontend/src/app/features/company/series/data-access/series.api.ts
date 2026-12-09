import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';

export type SeriesReset = 'Never' | 'FiscalYear' | 'Month';

export interface DocumentType {
  code: string;
  name: string;
  module: string;
}

export interface Series {
  id: string;
  /** null = every branch; a branch's own active series wins over it. */
  branchId: string | null;
  branchName: string | null;
  documentType: string;
  documentName: string;
  name: string;
  prefix: string;
  suffix: string | null;
  digits: number;
  reset: SeriesReset;
  isActive: boolean;
  remarks: string | null;
  /** A number was taken: no delete, no new reset. */
  used: boolean;
  /** The next number as of today. */
  next: string;
}

export interface SeriesSetup {
  types: DocumentType[];
  series: Series[];
  /** Today's financial year as {FY} prints it ("2627"). */
  fyCode: string | null;
}

export type SaveSeries = Pick<Series, 'branchId' | 'documentType' | 'name' | 'prefix' | 'suffix' | 'digits' | 'reset' | 'isActive' | 'remarks'>;

export interface SeriesPreview {
  text: string;
  seriesName: string;
}

export const SERIES_RESETS: { value: SeriesReset; label: string }[] = [
  { value: 'FiscalYear', label: 'Every financial year' },
  { value: 'Month', label: 'Every month' },
  { value: 'Never', label: 'Never' },
];

export const SERIES_TOKENS = ['{FY}', '{YYYY}', '{YY}', '{MM}'] as const;

/** The number a series prints (same rules as the API's SeriesService.Format). */
export function seriesSample(s: Pick<Series, 'prefix' | 'suffix' | 'digits'>, number: number, date: Date, fyCode: string | null): string {
  const fill = (text: string) =>
    text
      .replaceAll('{FY}', fyCode ?? '')
      .replaceAll('{YYYY}', String(date.getFullYear()))
      .replaceAll('{YY}', String(date.getFullYear() % 100).padStart(2, '0'))
      .replaceAll('{MM}', String(date.getMonth() + 1).padStart(2, '0'));
  return fill(s.prefix) + String(number).padStart(s.digits, '0') + fill(s.suffix ?? '');
}

/** /api/series — the numbering engine of every document. */
@Injectable({ providedIn: 'root' })
export class SeriesApi {
  private readonly http = inject(HttpClient);

  setup(): Observable<SeriesSetup> {
    return this.http.get<SeriesSetup>('/api/series');
  }

  create(body: SaveSeries): Observable<Series> {
    return this.http.post<Series>('/api/series', body);
  }

  update(id: string, body: SaveSeries): Observable<Series> {
    return this.http.put<Series>(`/api/series/${id}`, body);
  }

  remove(id: string): Observable<void> {
    return this.http.delete<void>(`/api/series/${id}`);
  }

  /** What the next document will be numbered; nothing is reserved. */
  next(type: string, branchId?: string | null, date?: string): Observable<SeriesPreview> {
    let params = new HttpParams().set('type', type);
    if (branchId) params = params.set('branchId', branchId);
    if (date) params = params.set('date', date);
    return this.http.get<SeriesPreview>('/api/series/next', { params });
  }
}

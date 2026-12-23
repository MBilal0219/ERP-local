import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { firstValueFrom, Observable } from 'rxjs';
import { saveBlob } from '../../../core/print/print.service';

/** The server's limit (ListExport.MaxRows). */
const MAX_EXPORT_ROWS = 20_000;

export type ListExportFormat = 'excel' | 'pdf';

/** What the server's list export takes: the list as the user sees it (cell text as shown). */
export interface ListExportBody {
  title: string;
  subtitle: string | null;
  columns: { header: string; number: boolean }[];
  rows: (string | null)[][];
}

/** Saves a list as Excel or as a PDF on the letterhead (central service; `POST api/print/list/{excel|pdf}`). */
@Injectable({ providedIn: 'root' })
export class ListExportService {
  private readonly http = inject(HttpClient);

  async download(format: ListExportFormat, body: ListExportBody): Promise<void> {
    const res = await firstValueFrom(this.http.post(`/api/print/list/${format}`, body, { responseType: 'blob', observe: 'response' }));
    const name = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(res.headers.get('content-disposition') ?? '')?.[1];
    saveBlob(res.body!, name ? decodeURIComponent(name) : `${body.title}.${format === 'excel' ? 'xlsx' : 'pdf'}`);
  }
}

/** Every row of a server-paged list for its current filters (all pages, 500 at a time; at most what an export takes). */
export async function allPages<T>(fetch: (page: number, pageSize: number) => Observable<{ items: T[]; total: number }>): Promise<T[]> {
  const rows: T[] = [];
  for (let page = 1; ; page++) {
    const r = await firstValueFrom(fetch(page, 500));
    rows.push(...r.items);
    if (r.items.length === 0 || rows.length >= Math.min(r.total, MAX_EXPORT_ROWS)) return rows.slice(0, MAX_EXPORT_ROWS);
  }
}

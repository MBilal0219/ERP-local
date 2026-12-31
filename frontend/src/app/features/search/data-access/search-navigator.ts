import { inject, Injectable } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toastError } from '../../../core/http/error-toast.interceptor';
import { SEARCH_MIN, SearchApi, SearchFilters } from './search.api';

/** Enter on a search (or a scanned bill): one record's full number opens it; anything else lists every match. */
@Injectable({ providedIn: 'root' })
export class SearchNavigator {
  private readonly api = inject(SearchApi);
  private readonly router = inject(Router);

  async go(text: string, kind?: SearchFilters['kind']): Promise<void> {
    const q = text.trim();
    if (q.length < SEARCH_MIN) return;
    try {
      const result = await firstValueFrom(this.api.search(q, 5, { kind }));
      if (result.exact) await this.router.navigateByUrl(result.exact);
      else await this.list(q, { kind });
    } catch (error) {
      toastError(error);
    }
  }

  /** The search page with this text and these filters (all in the URL, so it can be shared and reloaded). */
  list(q: string, filters: SearchFilters): Promise<boolean> {
    const params: Record<string, string> = {};
    if (q.trim()) params['q'] = q.trim();
    for (const [key, value] of Object.entries(filters)) {
      if (value !== undefined && value !== null && value !== '' && value !== false) params[key] = String(value);
    }
    return this.router.navigate(['/app/search'], { queryParams: params });
  }
}

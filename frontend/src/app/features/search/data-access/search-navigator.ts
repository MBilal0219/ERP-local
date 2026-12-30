import { inject, Injectable } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toastError } from '../../../core/http/error-toast.interceptor';
import { SEARCH_MIN, SearchApi } from './search.api';

/** Enter on a search (or a scanned bill): one record's full number opens it; anything else lists every match. */
@Injectable({ providedIn: 'root' })
export class SearchNavigator {
  private readonly api = inject(SearchApi);
  private readonly router = inject(Router);

  async go(text: string): Promise<void> {
    const q = text.trim();
    if (q.length < SEARCH_MIN) return;
    try {
      const result = await firstValueFrom(this.api.search(q, 5));
      if (result.exact) await this.router.navigateByUrl(result.exact);
      else await this.router.navigate(['/app/search'], { queryParams: { q } });
    } catch (error) {
      toastError(error);
    }
  }
}

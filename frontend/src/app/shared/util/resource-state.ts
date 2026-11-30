import { signal, untracked } from '@angular/core';
import { firstValueFrom, Observable } from 'rxjs';
import { problemMessage } from '../../core/http/problem';

/**
 * Minimal loading / data / error holder for list pages (every list needs the three states).
 * `const users = new ResourceState<UserRow[]>(); await users.load(api.users().pipe(map(r => r.items)));`
 */
export class ResourceState<T> {
  readonly data = signal<T | null>(null);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);

  async load(source: Observable<T>): Promise<void> {
    this.loading.set(true);
    this.error.set(null);
    try {
      this.data.set(await firstValueFrom(source));
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.loading.set(false);
    }
  }

  /**
   * Silent re-fetch for live updates: keeps the current rows on screen (no skeleton, no jump) and only swaps them
   * when the new data arrives. A failed refresh keeps the old rows; it shows the error only when there is nothing to show.
   */
  async refresh(source: Observable<T>): Promise<void> {
    // untracked: pages call this inside effects; reading data there would re-run the effect on every answer
    if (untracked(this.data) === null) return this.load(source);
    try {
      this.data.set(await firstValueFrom(source));
      this.error.set(null);
    } catch {
      // keep the rows we have; the next event or a manual reload tries again
    }
  }
}

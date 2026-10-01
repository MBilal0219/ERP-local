import { signal } from '@angular/core';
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
}
